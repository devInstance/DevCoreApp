using System.Collections.Generic;

namespace DevInstance.DevCoreApp.Shared.Model.Core.ImportExport;

public class ImportParseResult
{
    public List<string> Headers { get; set; } = new();

    /// <summary>Per column (same order as <see cref="Headers"/>), the first non-blank value in the file, or "" — shown while mapping.</summary>
    public List<string> SampleValues { get; set; } = new();
    public int RowCount { get; set; }
    public ImportFileFormat Format { get; set; }
}
