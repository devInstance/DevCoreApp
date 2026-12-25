using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Localization;

namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

/// <summary>
/// Use instead of <c>DataAnnotationsValidator</c>, whose standard messages exist in English only. The same rules
/// run; only the messages of the standard attributes are translated. For a text of its own a DTO sets
/// <c>ErrorMessageResourceType</c> and <c>ErrorMessageResourceName</c>, which are left alone.
/// </summary>
public sealed class LocalizedValidator : ComponentBase, IDisposable
{
    private ValidationMessageStore messages = default!;
    private EditContext? context;

    [CascadingParameter] private EditContext? CurrentEditContext { get; set; }

    [Inject] private IStringLocalizer<ValidationMessages> Localizer { get; set; } = default!;

    protected override void OnInitialized()
    {
        context = CurrentEditContext ?? throw new InvalidOperationException($"{nameof(LocalizedValidator)} must be inside an EditForm.");
        messages = new ValidationMessageStore(context);
        context.OnFieldChanged += OnFieldChanged;
        context.OnValidationRequested += OnValidationRequested;
    }

    private void OnFieldChanged(object? sender, FieldChangedEventArgs e)
    {
        var field = e.FieldIdentifier;
        if (field.Model.GetType().GetProperty(field.FieldName) is not { } property)
        {
            return;
        }

        var results = new List<ValidationResult>();
        Validator.TryValidateProperty(property.GetValue(field.Model),
            new ValidationContext(field.Model) { MemberName = property.Name }, results);
        messages.Clear(field);
        foreach (var result in results)
        {
            messages.Add(field, GetMessage(Localizer, field.Model, property.Name, result));
        }
        context!.NotifyValidationStateChanged();
    }

    private void OnValidationRequested(object? sender, ValidationRequestedEventArgs e)
    {
        var model = context!.Model;
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        messages.Clear();
        foreach (var result in results)
        {
            var members = result.MemberNames.DefaultIfEmpty(string.Empty);
            foreach (var member in members)
            {
                messages.Add(new FieldIdentifier(model, member), GetMessage(Localizer, model, member, result));
            }
        }
        context.NotifyValidationStateChanged();
    }

    /// <summary>The message to show for a failed rule. Public for tests.</summary>
    public static string GetMessage(IStringLocalizer localizer, object model, string member, ValidationResult result)
    {
        var original = result.ErrorMessage ?? "";
        if (ClientLanguage.IsEnglish || model.GetType().GetProperty(member) is not { } property)
        {
            return original;
        }

        // A result does not say which attribute it is from: it is the one that gives this message.
        var value = property.GetValue(model);
        var validation = new ValidationContext(model) { MemberName = member, DisplayName = DisplayName(property) };
        var attribute = property.GetCustomAttributes<ValidationAttribute>(inherit: true)
            .FirstOrDefault(a => a.GetValidationResult(value, validation)?.ErrorMessage == original);

        return attribute is null or { ErrorMessageResourceType: not null } ? original : Translate(localizer, attribute) ?? original;
    }

    private static string DisplayName(PropertyInfo property) =>
        property.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? property.Name;

    private static string? Translate(IStringLocalizer text, ValidationAttribute attribute) => attribute switch
    {
        RequiredAttribute => text["Required"],
        EmailAddressAttribute => text["Email"],
        PhoneAttribute => text["Phone"],
        CompareAttribute { OtherProperty: "Password" } => text["PasswordMismatch"],
        CompareAttribute => text["Mismatch"],
        StringLengthAttribute { MinimumLength: > 0 } a => text["Length", a.MinimumLength, a.MaximumLength],
        StringLengthAttribute a => text["MaxLength", a.MaximumLength],
        MaxLengthAttribute a => text["MaxLength", a.Length],
        MinLengthAttribute a => text["MinLength", a.Length],
        RangeAttribute a => text["Range", a.Minimum, a.Maximum],
        _ => null
    };

    public void Dispose()
    {
        if (context != null)
        {
            context.OnFieldChanged -= OnFieldChanged;
            context.OnValidationRequested -= OnValidationRequested;
        }
    }
}
