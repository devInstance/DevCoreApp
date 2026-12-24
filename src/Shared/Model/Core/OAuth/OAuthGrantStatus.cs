using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using DevInstance.WebServiceToolkit.Common.Model;

namespace DevInstance.DevCoreApp.Shared.Model.Core.OAuth;

public static class OAuthGrantStatus
{
    public const string Active = "Active";
    public const string Revoked = "Revoked";
}
