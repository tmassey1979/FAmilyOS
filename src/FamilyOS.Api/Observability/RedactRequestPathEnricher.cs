using Serilog.Core;
using Serilog.Events;

namespace FamilyOS.Api.Observability;

/// <summary>
/// ASP.NET Core adds the raw request path to the logging scope of every log written during a
/// request. This enricher replaces it (and any Path property) with the redacted form before any
/// sink sees the event.
/// </summary>
public sealed class RedactRequestPathEnricher : ILogEventEnricher
{
    private static readonly string[] PathProperties = ["RequestPath", "Path"];

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var name in PathProperties)
        {
            if (logEvent.Properties.TryGetValue(name, out var value)
                && value is ScalarValue { Value: string path })
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue(TelemetryRedactor.RedactPath(path))));
            }
        }
    }
}
