using System.Diagnostics.Eventing.Reader;
using System.Xml.Linq;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Health;

/// <summary>
/// Reads the start-up time from Windows' own diagnostics record: event 100 in the
/// Microsoft-Windows-Diagnostics-Performance operational log, whose BootTime value is the
/// start's duration in milliseconds. Bastion only reads the log; it never writes to it or
/// changes its settings. Without the log or the rights to read it there is no value. When
/// Windows started comes from the time it has been running, which counts sleep too.
/// </summary>
public sealed class BootPerformanceSource : IBootTimeSource
{
    #region Constants
    private const string LogName = "Microsoft-Windows-Diagnostics-Performance/Operational";
    private const string BootQuery = "*[System[(EventID=100)]]";
    private const string BootTimeName = "BootTime";
    #endregion

    #region Public Methods
    public BootRecord? ReadLatest()
    {
        try
        {
            EventLogQuery query = new EventLogQuery(LogName, PathType.LogName, BootQuery) { ReverseDirection = true };
            using EventLogReader reader = new EventLogReader(query);
            using EventRecord? record = reader.ReadEvent();
            if (record == null || record.TimeCreated == null)
                return null;

            long? milliseconds = ParseBootTime(record.ToXml());
            if (milliseconds == null || milliseconds.Value <= 0)
                return null;
            return new BootRecord { Duration = TimeSpan.FromMilliseconds(milliseconds.Value), RecordedAt = new DateTimeOffset(record.TimeCreated.Value.ToUniversalTime(), TimeSpan.Zero) };
        }
        catch (EventLogException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public DateTimeOffset ReadStartedAt()
    {
        return DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Finds the BootTime value in an event's XML, or null when it has none.
    /// </summary>
    public static long? ParseBootTime(string eventXml)
    {
        try
        {
            XDocument document = XDocument.Parse(eventXml);
            XElement? data = document.Descendants().FirstOrDefault(e => string.Equals(e.Name.LocalName, "Data", StringComparison.Ordinal) && string.Equals((string?)e.Attribute("Name"), BootTimeName, StringComparison.Ordinal));
            if (data == null)
                return null;
            if (long.TryParse(data.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long value))
                return value;
            return null;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }
    #endregion
}
