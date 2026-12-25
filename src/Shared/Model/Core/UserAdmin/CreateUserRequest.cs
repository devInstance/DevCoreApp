using System.ComponentModel.DataAnnotations;

namespace DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;

/// <summary>Body of <c>POST api/users</c>.</summary>
public class CreateUserRequest
{
    [Required]
    public UserProfileItem User { get; set; }

    [Required]
    public string Role { get; set; }

    /// <summary>Public id of the organization to place the user in; null = the caller's primary organization.</summary>
    public string OrganizationId { get; set; }

    /// <summary>Language of the invitation, saved as the new user's; null = that of the page it is sent from, not saved.</summary>
    public string? Language { get; set; }
}
