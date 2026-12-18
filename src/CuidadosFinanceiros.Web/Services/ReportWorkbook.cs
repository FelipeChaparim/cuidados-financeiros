using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace CuidadosFinanceiros.Web.Services;

internal static class ReportWorkbook
{
    private const string Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Packaging = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Relationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Types = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const decimal FirstAmountWithMoreThan13WholeDigits = 10_000_000_000_000m;
    private static readonly CultureInfo Brazilian = CultureInfo.GetCultureInfo("pt-BR");

    internal static byte[] Write(IReadOnlyList<ReportSheet> sheets)
    {
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteXml(archive, "[Content_Types].xml", xml =>
            {
                xml.WriteStartElement("Types", Types);
                ContentType(xml, "Default", "Extension", "rels", "application/vnd.openxmlformats-package.relationships+xml");
                ContentType(xml, "Default", "Extension", "xml", "application/xml");
                ContentType(xml, "Override", "PartName", "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
                ContentType(xml, "Override", "PartName", "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
                for (var index = 1; index <= sheets.Count; index++)
                    ContentType(xml, "Override", "PartName", $"/xl/worksheets/sheet{index}.xml",
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
                xml.WriteEndElement();
            });
            WriteXml(archive, "_rels/.rels", xml =>
            {
                xml.WriteStartElement("Relationships", Packaging);
                Link(xml, 1, "officeDocument", "xl/workbook.xml");
                xml.WriteEndElement();
            });
            WriteXml(archive, "xl/_rels/workbook.xml.rels", xml =>
            {
                xml.WriteStartElement("Relationships", Packaging);
                for (var index = 1; index <= sheets.Count; index++)
                    Link(xml, index, "worksheet", $"worksheets/sheet{index}.xml");
                Link(xml, sheets.Count + 1, "styles", "styles.xml");
                xml.WriteEndElement();
            });
            WriteXml(archive, "xl/workbook.xml", xml =>
            {
                xml.WriteStartElement("workbook", Spreadsheet);
                xml.WriteStartElement("bookViews");
                xml.WriteStartElement("workbookView");
                xml.WriteEndElement();
                xml.WriteEndElement();
                xml.WriteStartElement("sheets");
                for (var index = 0; index < sheets.Count; index++)
                {
                    xml.WriteStartElement("sheet");
                    xml.WriteAttributeString("name", sheets[index].Name);
                    xml.WriteAttributeString("sheetId", (index + 1).ToString(CultureInfo.InvariantCulture));
                    xml.WriteAttributeString("r", "id", Relationship, $"rId{index + 1}");
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
                xml.WriteEndElement();
            });
            using (var styles = new StreamWriter(archive.CreateEntry("xl/styles.xml", CompressionLevel.Fastest).Open(), new UTF8Encoding(false)))
                styles.Write(Styles);
            for (var index = 0; index < sheets.Count; index++)
            {
                var sheet = sheets[index];
                WriteXml(archive, $"xl/worksheets/sheet{index + 1}.xml", xml => WriteSheet(xml, sheet));
            }
        }
        return bytes.ToArray();
    }

    private static void WriteSheet(XmlWriter xml, ReportSheet sheet)
    {
        xml.WriteStartElement("worksheet", Spreadsheet);
        xml.WriteStartElement("sheetViews");
        xml.WriteStartElement("sheetView");
        xml.WriteAttributeString("workbookViewId", "0");
        xml.WriteStartElement("pane");
        xml.WriteAttributeString("ySplit", "1");
        xml.WriteAttributeString("topLeftCell", "A2");
        xml.WriteAttributeString("activePane", "bottomLeft");
        xml.WriteAttributeString("state", "frozen");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteStartElement("cols");
        for (var column = 1; column <= sheet.Headers.Length; column++)
        {
            xml.WriteStartElement("col");
            var key = column.ToString(CultureInfo.InvariantCulture);
            xml.WriteAttributeString("min", key);
            xml.WriteAttributeString("max", key);
            xml.WriteAttributeString("width", Math.Clamp(sheet.Headers[column - 1].Length + 8, 18, 36)
                .ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("customWidth", "1");
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteStartElement("sheetData");
        WriteRow(xml, 1, sheet.Headers.Select(label => new ReportCell(label, Style: ReportCellStyle.Header)));
        var number = 1;
        foreach (var row in sheet.Rows) WriteRow(xml, ++number, row);
        xml.WriteEndElement();
        xml.WriteStartElement("autoFilter");
        xml.WriteAttributeString("ref", $"A1:{ColumnName(sheet.Headers.Length)}{number}");
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WriteRow(XmlWriter xml, int row, IEnumerable<ReportCell> cells)
    {
        xml.WriteStartElement("row");
        xml.WriteAttributeString("r", row.ToString(CultureInfo.InvariantCulture));
        var column = 0;
        foreach (var cell in cells)
        {
            // Reserve two of Excel's 15 significant digits for cents.
            var preserveCents = cell.Style == ReportCellStyle.Money && cell.Number is { } amount &&
                Math.Abs(amount) >= FirstAmountWithMoreThan13WholeDigits;
            xml.WriteStartElement("c");
            xml.WriteAttributeString("r", $"{ColumnName(++column)}{row}");
            xml.WriteAttributeString("s", ((int)(preserveCents ? ReportCellStyle.Text : cell.Style)).ToString(CultureInfo.InvariantCulture));
            if (!preserveCents && cell.Number is { } number)
            {
                xml.WriteAttributeString("t", "n");
                xml.WriteElementString("v", number.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                xml.WriteAttributeString("t", "inlineStr");
                xml.WriteStartElement("is");
                xml.WriteStartElement("t");
                xml.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
                var display = preserveCents ? cell.Number!.Value.ToString("C2", Brazilian) : cell.Display;
                xml.WriteString(XmlText(display));
                xml.WriteEndElement();
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    }

    private static string ColumnName(int index)
    {
        var name = "";
        for (; index > 0; index = (index - 1) / 26)
            name = (char)('A' + (index - 1) % 26) + name;
        return name;
    }

    private static string XmlText(string value)
    {
        var output = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            if (!rune.IsBmp || XmlConvert.IsXmlChar((char)rune.Value)) output.Append(rune);
            else output.Append('\uFFFD');
        }
        return output.ToString();
    }

    private static void WriteXml(ZipArchive archive, string path, Action<XmlWriter> write)
    {
        using var output = archive.CreateEntry(path, CompressionLevel.Fastest).Open();
        using var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        writer.WriteStartDocument();
        write(writer);
        writer.WriteEndDocument();
    }

    private static void ContentType(XmlWriter xml, string tag, string key, string part, string content)
    {
        xml.WriteStartElement(tag);
        xml.WriteAttributeString(key, part);
        xml.WriteAttributeString("ContentType", content);
        xml.WriteEndElement();
    }

    private static void Link(XmlWriter xml, int id, string type, string target)
    {
        xml.WriteStartElement("Relationship");
        xml.WriteAttributeString("Id", $"rId{id}");
        xml.WriteAttributeString("Type", $"{Relationship}/{type}");
        xml.WriteAttributeString("Target", target);
        xml.WriteEndElement();
    }

    private const string Styles = """
        <?xml version="1.0" encoding="UTF-8"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="2">
            <numFmt numFmtId="164" formatCode="[$R$-416] #,##0.00;-[$R$-416] #,##0.00" />
            <numFmt numFmtId="165" formatCode="dd/mm/yyyy" />
          </numFmts>
          <fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts>
          <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
          <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="6">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="10" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="1" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
          </cellXfs>
          <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """;
}
