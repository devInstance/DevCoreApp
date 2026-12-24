using DevInstance.WebServiceToolkit.Common.Model;
using System;
using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Shared.Model.Core;

public class EntityItem : IModelItem
{
    public string Id { get; set; }

    public UserProfileItem CreatedBy { get; set; }
    public DateTime CreateDate { get; set; }

    public UserProfileItem UpdatedBy { get; set; }
    public DateTime UpdateDate { get; set; }
}
