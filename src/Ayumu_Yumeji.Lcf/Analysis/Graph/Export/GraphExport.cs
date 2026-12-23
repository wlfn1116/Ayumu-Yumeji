using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Ayumu_Yumeji.Lcf;

public static partial class GraphExport
{
    private static string Clean(string text)
    {
        foreach (char c in text)
            if (!XmlConvert.IsXmlChar(c) && !char.IsSurrogate(c)) return Strip(text);
        return text;
    }

    private static string Strip(string text)
    {
        var clean = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) clean.Append(c).Append(text[++i]);
            else if (XmlConvert.IsXmlChar(c)) clean.Append(c);
        }
        return clean.ToString();
    }

    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Colour(int rgb) => $"#{rgb & 0xFFFFFF:x6}";

    public static byte[] Json(ExportGraph graph)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("center", graph.Center);
            json.WriteStartArray("maps");
            foreach (var map in graph.Maps)
            {
                json.WriteStartObject();
                json.WriteNumber("number", map.Id);
                json.WriteString("name", Clean(map.Name));
                json.WriteNumber("x", map.X);
                json.WriteNumber("y", map.Y);
                if (map.Distance >= 0) json.WriteNumber("distance", map.Distance);
                else json.WriteNull("distance");
                if (map.World > 0) json.WriteNumber("world", map.World);
                else json.WriteNull("world");
                json.WriteBoolean("noWayIn", map.NoWayIn);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("links");
            foreach (var link in graph.Links)
            {
                json.WriteStartObject();
                json.WriteNumber("from", link.A);
                json.WriteNumber("to", link.B);
                JsonWay(json, "forth", link.Forth);
                JsonWay(json, "back", link.Back);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return stream.ToArray();
    }

    private static void JsonWay(Utf8JsonWriter json, string name, ExportWay way)
    {
        json.WriteStartObject(name);
        json.WriteString("kind", way.KindName);
        json.WriteNumber("teleports", way.Count);
        if (way.First is { } at)
        {
            json.WriteStartObject("first");
            json.WriteNumber("map", at.Map);
            json.WriteNumber("event", at.Event);
            json.WriteNumber("page", at.Page);
            json.WriteNumber("line", at.Line);
            json.WriteNumber("x", at.X);
            json.WriteNumber("y", at.Y);
            json.WriteNumber("through", at.Through);
            json.WriteEndObject();
        }
        else json.WriteNull("first");
        json.WriteEndObject();
    }

    private static readonly (string Id, string Name, string Type)[] NodeKeys =
    [
        ("name", "name", "string"), ("x", "x", "float"), ("y", "y", "float"), ("distance", "distance", "int"), ("world", "world", "int"), ("nowayin", "noWayIn", "boolean"),
    ];

    private static readonly (string Id, string Name, string Type)[] EdgeKeys =
    [
        ("kind", "kind", "string"), ("teleports", "teleports", "int"), ("firstmap", "firstMap", "int"), ("firstevent", "firstEvent", "int"),
        ("firstpage", "firstPage", "int"), ("firstline", "firstLine", "int"), ("firstx", "firstX", "int"), ("firsty", "firstY", "int"), ("firstthrough", "firstThrough", "int"),
    ];

    public static byte[] GraphMl(ExportGraph graph) => Xml(xml =>
    {
        xml.WriteStartElement("graphml", "http://graphml.graphdrawing.org/xmlns");
        Key(xml, "center", "center", "graph", "int");
        foreach (var (id, name, type) in NodeKeys) Key(xml, id, name, "node", type);
        foreach (var (id, name, type) in EdgeKeys) Key(xml, id, name, "edge", type);
        xml.WriteStartElement("graph");
        xml.WriteAttributeString("id", "maps");
        xml.WriteAttributeString("edgedefault", "directed");
        Data(xml, "center", graph.Center.ToString(CultureInfo.InvariantCulture));
        foreach (var map in graph.Maps)
        {
            xml.WriteStartElement("node");
            xml.WriteAttributeString("id", $"n{map.Id}");
            Data(xml, "name", Clean(map.Name));
            Data(xml, "x", Number(map.X));
            Data(xml, "y", Number(map.Y));
            if (map.Distance >= 0) Data(xml, "distance", map.Distance.ToString(CultureInfo.InvariantCulture));
            if (map.World > 0) Data(xml, "world", map.World.ToString(CultureInfo.InvariantCulture));
            Data(xml, "nowayin", map.NoWayIn ? "true" : "false");
            xml.WriteEndElement();
        }
        int edges = 0;
        foreach (var link in graph.Links)
        {
            if (link.Forth.Count > 0) Edge(xml, edges++, link.A, link.B, link.Forth);
            if (link.Back.Count > 0) Edge(xml, edges++, link.B, link.A, link.Back);
        }
        xml.WriteEndElement();
        xml.WriteEndElement();
    });

    private static byte[] Xml(Action<XmlWriter> write)
    {
        using var stream = new MemoryStream();
        using (var xml = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), CloseOutput = false }))
        {
            xml.WriteStartDocument();
            write(xml);
            xml.WriteEndDocument();
        }
        return stream.ToArray();
    }

    private static void Key(XmlWriter xml, string id, string name, string domain, string type)
    {
        xml.WriteStartElement("key");
        xml.WriteAttributeString("id", id);
        xml.WriteAttributeString("for", domain);
        xml.WriteAttributeString("attr.name", name);
        xml.WriteAttributeString("attr.type", type);
        xml.WriteEndElement();
    }

    private static void Data(XmlWriter xml, string key, string value)
    {
        xml.WriteStartElement("data");
        xml.WriteAttributeString("key", key);
        xml.WriteString(value);
        xml.WriteEndElement();
    }

    private static void Edge(XmlWriter xml, int number, int from, int to, ExportWay way)
    {
        xml.WriteStartElement("edge");
        xml.WriteAttributeString("id", $"e{number}");
        xml.WriteAttributeString("source", $"n{from}");
        xml.WriteAttributeString("target", $"n{to}");
        Data(xml, "kind", way.KindName);
        Data(xml, "teleports", way.Count.ToString(CultureInfo.InvariantCulture));
        if (way.First is { } at)
        {
            ReadOnlySpan<int> values = [at.Map, at.Event, at.Page, at.Line, at.X, at.Y, at.Through];
            for (int i = 0; i < values.Length; i++) Data(xml, EdgeKeys[2 + i].Id, values[i].ToString(CultureInfo.InvariantCulture));
        }
        xml.WriteEndElement();
    }
}
