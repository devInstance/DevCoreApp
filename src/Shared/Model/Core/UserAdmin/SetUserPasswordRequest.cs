using System.ComponentModel.DataAnnotations;

namespace DevInstance.DevCoreApp.Shared.Model.Core.UserAdmin;

/// <summary>Body of <c>PUT api/users/{id}/password</c> (an administrator setting a user's password).</summary>
public class SetUserPasswordRequest
{
    [Required]
    [StringLength(100, MinimumLength = 6)]
    public string Password { get; set; }
}
