using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

/// <summary>Where the browser goes next: the client's redirect URI with the code (or the error).</summary>
public class OAuthConsentResult
{
    public string RedirectUrl { get; set; } = string.Empty;
}
