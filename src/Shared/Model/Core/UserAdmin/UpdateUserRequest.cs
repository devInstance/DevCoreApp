using System.ComponentModel.DataAnnotations;

namespace DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;

/// <summary>Body of <c>PUT api/users/{id}</c>.</summary>
public class UpdateUserRequest
{
    [Required]
    public UserProfileItem User { get; set; }

    [Required]
    public string Role { get; set; }
}
