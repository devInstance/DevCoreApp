using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

public class OAuthConsentApproval
{
    /// <summary>Public id of the organization to bind the connection to.</summary>
    [Required]
    [Display(Name = "Organization")]
    public string OrganizationId { get; set; } = string.Empty;
}
