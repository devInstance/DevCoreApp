# syntax=docker/dockerfile:1
#
# DevCoreApp app image: the API host plus both WASM clients (Desktop at /, Mobile at /mobile).
#
#   docker buildx build --platform linux/arm64 -t devcoreapp/app:<sha> .     # EC2 Graviton
#   docker build -t devcoreapp/app:dev .                                     # your machine's arch
#
# The SDK stage always runs on the BUILD machine's own platform and cross-publishes for the
# target (-a $TARGETARCH), so an arm64 image builds at native speed on an x64 agent.
# The build machine must be linux/amd64: DartSassBuilder (Desktop's SCSS) ships a V8 native
# for linux-x64 only. TypeScript needs no Node here — the compiled scripts are committed and
# the CompileTypeScript target only prints a notice when tsc is missing.

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
# DartSassBuilder 1.1.0 is a net8.0 tool and this image has only the .NET 10 runtime: let it
# (and only build-time tools; the final image is unaffected) roll forward to the newest major.
ENV DOTNET_ROLL_FORWARD=Major
WORKDIR /src
COPY . .
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    dotnet publish src/Server/Api/DevCoreApp.Server.Api.csproj \
        -c Release \
        -a "$TARGETARCH" \
        -o /app \
        -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .

# Local file storage (StorageConfiguration:Provider=Local) writes here; mount a volume if used.
# Production uses S3 and leaves it empty.
RUN mkdir -p /app/App_Data && chown "$APP_UID" /app/App_Data

ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 8080

# Non-root user predefined in the .NET images (uid 1654).
USER $APP_UID

# Liveness only (/health has no dependency checks); the image has no curl, bash's /dev/tcp does.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]

ENTRYPOINT ["dotnet", "DevInstance.DevCoreApp.Server.Api.dll"]
