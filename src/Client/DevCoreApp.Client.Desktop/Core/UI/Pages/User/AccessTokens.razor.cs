using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Client.Desktop.Core.UI.Components;
using DevInstance.DevCoreApp.Client.Services.Core.AccessTokens;
using DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace DevInstance.DevCoreApp.Client.Desktop.Core.UI.Pages.User;

public partial class AccessTokens
{
    [Inject] private IPersonalAccessTokenService TokenService { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [CascadingParameter] private IServiceExecutionHost Host { get; set; } = default!;

    private AccessTokenList? list;

    private bool showCreateModal;
    private PersonalAccessTokenCreateRequest CreateRequest { get; set; } = new();

    /// <summary>Bound to the select; 0 = never expires.</summary>
    private int ExpiresInDays { get; set; } = 90;

    private PersonalAccessTokenCreateResult? createdResult;
    private bool copied;

    private void ShowCreateModal()
    {
        CreateRequest = new PersonalAccessTokenCreateRequest();
        ExpiresInDays = 90;
        showCreateModal = true;
    }

    private async Task OnCreateToken()
    {
        CreateRequest.ExpiresInDays = ExpiresInDays > 0 ? ExpiresInDays : null;
        await Host.ServiceReadAsync(
            async () => await TokenService.CreateMyTokenAsync(CreateRequest),
            result =>
            {
                showCreateModal = false;
                createdResult = result;
                copied = false;
            });
    }

    private async Task CopyToken()
    {
        if (createdResult != null)
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", createdResult.PlainTextToken);
            copied = true;
        }
    }

    private async Task CloseCreatedModal()
    {
        // Drop the plaintext from memory as soon as the user is done with it.
        createdResult = null;
        if (list != null)
        {
            await list.ReloadAsync();
        }
    }
}
