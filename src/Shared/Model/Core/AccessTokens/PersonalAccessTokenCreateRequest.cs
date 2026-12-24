using System;
using System.ComponentModel.DataAnnotations;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Shared.Model.Core.AccessTokens;

public class PersonalAccessTokenCreateRequest
{
    [Required]
    [StringLength(100, MinimumLength = 2)]
    [Display(Name = "Name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Lifetime in days from now; null = never expires. A count rather than a date so the server's
    /// clock decides, with no time-zone conversion on either side.
    /// </summary>
    [Range(1, 3650)]
    [Display(Name = "Expires in (days)")]
    public int? ExpiresInDays { get; set; }
}
