using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using DevInstance.DevCoreApp.Client.Services.Core.Auth;
using DevInstance.DevCoreApp.Shared.Model.Core.Authentication;
using Xunit;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core
{
    // Tabs share the stored session; a tab must not refresh with a token another tab already rotated.
    public class TokenRefresherTests
    {
        private sealed class MemoryStorage : ITokenStorage
        {
            public AuthTokens? Stored { get; set; }
            public Task<AuthTokens?> LoadAsync() => Task.FromResult(Stored);
            public Task SaveAsync(AuthTokens tokens) { Stored = tokens; return Task.CompletedTask; }
            public Task ClearAsync() { Stored = null; return Task.CompletedTask; }
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<RefreshTokenRequest, JwtLoginResponse> respond;
            private readonly HttpStatusCode status;
            public List<string> Sent { get; } = new();

            public StubHandler(Func<RefreshTokenRequest, JwtLoginResponse> respond, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.respond = respond;
                this.status = status;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var body = await request.Content!.ReadFromJsonAsync<RefreshTokenRequest>(cancellationToken);
                Sent.Add(body!.RefreshToken);
                if (status != HttpStatusCode.OK)
                {
                    // What IIS sends while it recycles or starts the app: an HTML page, not the API's JSON.
                    return new HttpResponseMessage(status) { Content = new StringContent("<html>Service Unavailable</html>") };
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(respond(body)) };
            }
        }

        private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) =>
                new(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.test/") };
        }

        private static TokenRefresher Create(AuthTokenStore store, StubHandler handler)
        {
            return new TokenRefresher(new Factory(handler), store) { RaceSettleDelay = TimeSpan.Zero };
        }

        private static AuthTokens Tokens(string name, TimeSpan expiresIn, bool sessionOnly = false) =>
            new($"access-{name}", $"refresh-{name}", DateTime.UtcNow.Add(expiresIn), sessionOnly);

        [Fact]
        public async Task UsesTokensAnotherTabRefreshed()
        {
            var storage = new MemoryStorage { Stored = Tokens("old", TimeSpan.FromMinutes(-1)) };
            var store = new AuthTokenStore(storage);
            await store.GetAsync();
            storage.Stored = Tokens("other-tab", TimeSpan.FromMinutes(10));
            var handler = new StubHandler(_ => throw new InvalidOperationException("must not refresh"));

            var token = await Create(store, handler).RefreshAsync("access-old");

            Assert.Equal("access-other-tab", token);
            Assert.Empty(handler.Sent);
            Assert.Equal("refresh-other-tab", store.Current?.RefreshToken);
        }

        [Fact]
        public async Task RefreshesWithTheStoredTokenWhenItIsDueToo()
        {
            var storage = new MemoryStorage { Stored = Tokens("old", TimeSpan.FromMinutes(-1)) };
            var store = new AuthTokenStore(storage);
            await store.GetAsync();
            storage.Stored = Tokens("other-tab", TimeSpan.FromMinutes(-1), sessionOnly: true);
            var handler = new StubHandler(_ => JwtLoginResponse.Success("access-new", "refresh-new", DateTime.UtcNow.AddMinutes(15)));

            var token = await Create(store, handler).RefreshAsync("access-old");

            Assert.Equal("access-new", token);
            Assert.Equal(new[] { "refresh-other-tab" }, handler.Sent);
            // The refresh keeps the sign-in's "Stay logged in" choice.
            Assert.True(storage.Stored?.SessionOnly);
        }

        [Fact]
        public async Task LosingASimultaneousRefreshKeepsTheSession()
        {
            var storage = new MemoryStorage { Stored = Tokens("old", TimeSpan.FromMinutes(-1)) };
            var store = new AuthTokenStore(storage);
            var handler = new StubHandler(_ =>
            {
                // The other tab's refresh won while this one was on the wire.
                storage.Stored = Tokens("other-tab", TimeSpan.FromMinutes(15));
                return JwtLoginResponse.Failure("Refresh token was just rotated.");
            });

            var token = await Create(store, handler).RefreshAsync("access-old");

            Assert.Equal("access-other-tab", token);
            Assert.NotNull(store.Current);
        }

        [Theory]
        [InlineData(HttpStatusCode.BadGateway)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public async Task ServerTroubleKeepsTheSession(HttpStatusCode status)
        {
            var storage = new MemoryStorage { Stored = Tokens("old", TimeSpan.FromMinutes(-1)) };
            var store = new AuthTokenStore(storage);
            var handler = new StubHandler(_ => throw new InvalidOperationException("not called"), status);

            var token = await Create(store, handler).RefreshAsync("access-old");

            Assert.Null(token);
            Assert.Equal("refresh-old", store.Current?.RefreshToken);
            Assert.Equal("refresh-old", storage.Stored?.RefreshToken);
        }

        [Fact]
        public async Task RejectedRefreshSignsOut()
        {
            var storage = new MemoryStorage { Stored = Tokens("old", TimeSpan.FromMinutes(-1)) };
            var store = new AuthTokenStore(storage);
            var handler = new StubHandler(_ => JwtLoginResponse.Failure("Refresh token has expired."));

            var token = await Create(store, handler).RefreshAsync("access-old");

            Assert.Null(token);
            Assert.Null(store.Current);
            Assert.Null(storage.Stored);
        }
    }
}
