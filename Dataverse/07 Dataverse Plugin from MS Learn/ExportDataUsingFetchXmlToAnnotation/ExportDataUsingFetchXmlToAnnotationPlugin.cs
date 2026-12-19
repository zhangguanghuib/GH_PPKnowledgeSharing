using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace FetchXmlAnnotationSample
{
    public sealed class ExportDataUsingFetchXmlToAnnotationPlugin : IPlugin
    {
        internal const string Subject = "Export Data Using FetchXml To Csv";
        internal const string FileName = "exportdatausingfetchxml.csv";
        internal const string Marker = "Created by aia_ExportDataUsingFetchXmlToAnnotation.";
        private const int MaxRows = 1000;
        private const int PageSize = 250;
        private const int MaxCsvBytes = 1024 * 1024;

        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            if (!context.InputParameters.TryGetValue("FetchXml", out var input) ||
                !(input is string fetchXml) || string.IsNullOrWhiteSpace(fetchXml))
            {
                throw new InvalidPluginExecutionException("A nonempty FetchXml string is required.");
            }

            var fetch = ParseFetch(fetchXml);
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);
            var rows = ReadRows(service, fetch);
            var note = new Entity("annotation")
            {
                ["subject"] = Subject,
                ["filename"] = FileName,
                ["notetext"] = Marker,
                ["mimetype"] = "text/csv",
                ["documentbody"] = Convert.ToBase64String(CreateCsv(rows))
            };
            context.OutputParameters["AnnotationId"] = service.Create(note);
        }

        private static XmlElement ParseFetch(string fetchXml)
        {
            var document = new XmlDocument { XmlResolver = null };
            try
            {
                using (var text = new StringReader(fetchXml))
                using (var reader = XmlReader.Create(text, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    MaxCharactersInDocument = 64 * 1024,
                    XmlResolver = null
                }))
                {
                    document.Load(reader);
                }
            }
            catch (XmlException ex)
            {
                throw new InvalidPluginExecutionException("FetchXml must be valid XML without a DTD and at most 64 Ki characters.", ex);
            }

            var fetch = document.DocumentElement;
            if (fetch == null || fetch.Name != "fetch" || fetch.NamespaceURI.Length != 0 ||
                fetch.HasAttribute("page") || fetch.HasAttribute("paging-cookie") || fetch.HasAttribute("count"))
            {
                throw new InvalidPluginExecutionException("Supply a fetch query without page, paging-cookie, or count. The action controls paging.");
            }
            if (fetch.HasAttribute("top") &&
                (!int.TryParse(fetch.GetAttribute("top"), NumberStyles.None, CultureInfo.InvariantCulture, out var top) ||
                 top < 1 || top > MaxRows))
            {
                throw new InvalidPluginExecutionException($"FetchXml top must be between 1 and {MaxRows}.");
            }
            return fetch;
        }

        private static List<Entity> ReadRows(IOrganizationService service, XmlElement fetch)
        {
            var rows = new List<Entity>();
            var hasTop = fetch.HasAttribute("top");
            if (!hasTop)
            {
                fetch.SetAttribute("count", PageSize.ToString(CultureInfo.InvariantCulture));
            }
            var page = 1;
            while (true)
            {
                var result = service.RetrieveMultiple(new FetchExpression(fetch.OuterXml));
                rows.AddRange(result.Entities);
                if (rows.Count > MaxRows || (!hasTop && result.MoreRecords && page >= MaxRows / PageSize))
                {
                    throw new InvalidPluginExecutionException($"The query exceeded the export limit. Narrow it to at most {MaxRows} rows.");
                }
                if (hasTop || !result.MoreRecords)
                {
                    return rows;
                }
                fetch.SetAttribute("page", (++page).ToString(CultureInfo.InvariantCulture));
                if (string.IsNullOrEmpty(result.PagingCookie))
                {
                    fetch.RemoveAttribute("paging-cookie");
                }
                else
                {
                    fetch.SetAttribute("paging-cookie", result.PagingCookie);
                }
            }
        }

        private static byte[] CreateCsv(List<Entity> rows)
        {
            var columns = rows.SelectMany(row => row.Attributes.Keys).Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal).ToArray();
            if (columns.Length == 0)
            {
                throw new InvalidPluginExecutionException("The query returned no values to export.");
            }

            using (var stream = new MemoryStream())
            {
                WriteCsvLine(stream, columns.Select(Quote));
                foreach (var row in rows)
                {
                    WriteCsvLine(stream, columns.Select(name =>
                        Quote(row.Attributes.TryGetValue(name, out var value) ? FormatValue(value) : string.Empty)));
                }
                return stream.ToArray();
            }
        }

        private static void WriteCsvLine(Stream stream, IEnumerable<string> fields)
        {
            var bytes = Encoding.UTF8.GetBytes(string.Join(",", fields) + "\r\n");
            if (stream.Length + bytes.Length > MaxCsvBytes)
            {
                throw new InvalidPluginExecutionException("The CSV exceeds 1 MiB. Narrow the export query.");
            }
            stream.Write(bytes, 0, bytes.Length);
        }

        private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

        private static string FormatValue(object value)
        {
            switch (value)
            {
                case AliasedValue alias: return FormatValue(alias.Value);
                case EntityReference reference: return reference.Id.ToString("D");
                case Money money: return money.Value.ToString(CultureInfo.InvariantCulture);
                case OptionSetValue option: return option.Value.ToString(CultureInfo.InvariantCulture);
                case OptionSetValueCollection options:
                    return string.Join(",", options.Select(item => item.Value.ToString(CultureInfo.InvariantCulture)));
                case DateTime date: return date.ToString("O", CultureInfo.InvariantCulture);
                case byte[] bytes: return Convert.ToBase64String(bytes);
                case string text:
                    var trimmed = text.TrimStart();
                    return (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0) ||
                        (text.Length > 0 && "\t\r\n".IndexOf(text[0]) >= 0) ? "'" + text : text;
                default: return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }
    }
}
