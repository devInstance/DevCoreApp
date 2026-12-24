using System.ComponentModel.DataAnnotations;
using DevInstance.DevCoreApp.Shared.Model.Core;
using DevInstance.DevCoreApp.Shared.Model.Core.Organizations;
using Xunit;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core;

public class BlankContactFieldTests
{
    private static bool IsValid(object model) => Validator.TryValidateObject(model, new ValidationContext(model), null, true);

    [Fact]
    public void An_emptied_optional_contact_field_is_valid()
    {
        Assert.True(IsValid(new OrganizationItem { Name = "East", Code = "EAST", Type = "Region", ContactPhone = "", ContactEmail = "" }));
        Assert.False(IsValid(new OrganizationItem { Name = "East", Code = "EAST", Type = "Region", ContactEmail = "nonsense" }));
        Assert.Null(new UserProfileItem { PhoneNumber = "" }.PhoneNumber);
    }
}
