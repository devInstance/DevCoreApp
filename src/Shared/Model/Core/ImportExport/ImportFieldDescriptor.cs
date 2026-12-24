using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Shared.Model.Core.ImportExport;

public class ImportFieldDescriptor
{
    public string Field { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
    public string DataType { get; set; } = "string";
    public string? Description { get; set; }

    /// <summary>Optional heading the mapping UI groups the field under (e.g. "Company"); null = ungrouped.</summary>
    public string? Group { get; set; }

    /// <summary>
    /// Other column headers that mean this field, e.g. a vendor export's spelling ("Person Linkedin Url").
    /// Auto-mapping matches them like <see cref="Field"/> and <see cref="Label"/>.
    /// </summary>
    public List<string> Aliases { get; set; } = new();
}
