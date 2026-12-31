using System.Text;
using System.Text.Json;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed record AuthoredSourceTarget(RevisionTarget Target, string Path, string? Node, string Text, string Region = "source")
{
    public const string Type = "source";
    public TargetProjectField Descriptor() => new(Target.FieldId, Type, true, JsonSerializer.SerializeToElement(Text));

    public static bool Valid(string text)
    {
        if (text.Contains('\0') || text.StartsWith('\uFEFF')) return false;
        try { return new UTF8Encoding(false, true).GetByteCount(text) <= 64 * 1024; }
        catch (EncoderFallbackException) { return false; }
    }

    public byte[] Replace(byte[] original, string text)
    {
        if (!Valid(text)) throw new InvalidDataException("Invalid authored text");
        string before = Node is null ? LegacyRead.Decode(original) : DirectNodeSave.RegionLiteral(original, Region).Text;
        if (before != Text) throw new InvalidDataException("Authored target no longer matches approved source");
        return Node is null ? LegacyRead.Encode(text, LegacyRead.HasBom(original)) : DirectNodeSave.ReplaceRegion(original, Region, text);
    }
}
