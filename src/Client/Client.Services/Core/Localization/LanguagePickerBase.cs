using DevInstance.DevCoreApp.Client.Services.Core.Auth;
using DevInstance.DevCoreApp.Client.Services.Core.Me;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

/// <summary>The behavior of the <c>LanguagePicker</c> component, which each client draws in its own style.</summary>
public abstract class LanguagePickerBase : ComponentBase
{
    [Inject] protected ClientLanguage Language { get; set; } = default!;
    [Inject] protected IStringLocalizer<Texts> L { get; set; } = default!;
    [Inject] private IMeService Me { get; set; } = default!;
    [Inject] private ICurrentUserState CurrentUser { get; set; } = default!;

    protected string Selected { get; private set; } = "";
    protected string? Error { get; private set; }

    protected override void OnInitialized() => Selected = Language.Current;

    protected async Task ChangeAsync(ChangeEventArgs e)
    {
        Error = null;
        Selected = e.Value?.ToString() ?? Language.Current;

        // Saved first: after the reload api/me would bring the old language back.
        if (CurrentUser.User != null)
        {
            var result = await Me.SetLanguageAsync(Selected);
            if (!result.Success)
            {
                Error = result.Errors?.FirstOrDefault()?.Message;
                Selected = Language.Current;
                return;
            }
        }

        await Language.SwitchAsync(Selected);
    }
}
