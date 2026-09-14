using System.Xml;
using System.Xml.Linq;

namespace Skaphe.Exporter.Worker;

public static class VeraPdfReport
{
    public static bool IsCompliant(string xml)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 10_000_000 });
            var report = XDocument.Load(reader);
            var results = report.Descendants().Where(x => x.Name.LocalName == "validationReport").ToArray();
            var summary = report.Descendants().SingleOrDefault(x => x.Name.LocalName == "batchSummary");
            if (summary is null || (string?)summary.Attribute("totalJobs") != "1" ||
                new[] { "failedToParse", "encrypted", "outOfMemory", "veraExceptions" }.Any(a => (string?)summary.Attribute(a) != "0")) return false;
            var counts = summary.Elements().SingleOrDefault(x => x.Name.LocalName == "validationReports");
            if (counts is null || (string?)counts.Attribute("nonCompliant") != "0" || (string?)counts.Attribute("failedJobs") != "0" || (string?)counts.Attribute("compliant") != "1") return false;
            return results.Length > 0 && results.All(x => (string?)x.Attribute("isCompliant") == "true") &&
                !report.Descendants().Any(x => x.Name.LocalName is "exceptionMessage" or "taskException" ||
                    (x.Name.LocalName is "failedToParse" or "encrypted" or "outOfMemory") && x.Value != "0");
        }
        catch (XmlException) { return false; }
        catch (InvalidOperationException) { return false; }
    }
}
