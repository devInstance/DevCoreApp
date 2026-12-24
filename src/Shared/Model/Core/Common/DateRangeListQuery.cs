using System;
using System.ComponentModel;
using DevInstance.WebServiceToolkit.Http.Query;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Common;

/// <summary>
/// A <see cref="ListQuery"/> with a UTC date range, used by the log-style endpoints.
/// </summary>
[QueryModel]
public class DateRangeListQuery : ListQuery
{
    private DateTime? startDate;
    private DateTime? endDate;

    public DateTime? StartDate { get => startDate; set => startDate = Utc(value); }
    public DateTime? EndDate { get => endDate; set => endDate = Utc(value); }
}
