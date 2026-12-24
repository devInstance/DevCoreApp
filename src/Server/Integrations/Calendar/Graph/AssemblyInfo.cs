// Copyright (c) DevInstance LLC. All rights reserved.

using System.Runtime.CompilerServices;

// The adapter's public surface is intentionally just ICalendarProvider and its factory. Mapping,
// the Graph client seam, the retry policy and cursor handling are all internal — which is precisely
// what needs testing, so the test assembly is granted access rather than widening the API.
[assembly: InternalsVisibleTo("DevInstance.DevCoreApp.Server.Integrations.Calendar.Graph.Tests")]
