using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;

namespace Confectory.AndroidExport;

public static class NativePackageInspection
{
    private const ulong Page = 16 * 1024;
    private const uint Load = 1, GnuRelro = 0x6474e552, Write = 2;
    private readonly record struct Range(ulong Start, ulong End);

    public sealed record ElfReport(bool HeaderTableValid, int LoadCount, bool Load16KiBAligned,
        int RelroCount, bool RelroEnds16KiBAligned, int UnalignedEndsAtLoadEnd,
        bool RelroLayout16KiBCompatible)
    {
        // Keep the original stricter raw-end criterion for existing callers.
        public bool StrictAligned => Load16KiBAligned && RelroEnds16KiBAligned;
        public bool AndroidStatic16KiBCompatible => Load16KiBAligned && RelroLayout16KiBCompatible;
    }

    public static bool Elf64Aligned(byte[] data) => AnalyzeElf64(data).StrictAligned;

    public static ElfReport AnalyzeElf64(ReadOnlySpan<byte> data)
    {
        static ElfReport Invalid() => new(false, 0, false, 0, false, 0, false);
        if (data.Length < 64 || !data.StartsWith("\u007fELF"u8)
            || data[4] != 2 || data[5] != 1) return Invalid();
        ulong table = BinaryPrimitives.ReadUInt64LittleEndian(data[32..]);
        int size = BinaryPrimitives.ReadUInt16LittleEndian(data[54..]);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data[56..]);
        if (size < 56 || count == 0 || table > (ulong)data.Length ||
            (ulong)count * (ulong)size > (ulong)data.Length - table) return Invalid();

        var writable = new List<Range>();
        var relro = new List<Range>();
        int loads = 0;
        bool aligned = true;
        for (int i = 0; i < count; i++)
        {
            var p = data.Slice((int)table + i * size, 56);
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(p);
            if (type is not (Load or GnuRelro)) continue;
            ulong address = BinaryPrimitives.ReadUInt64LittleEndian(p[16..]);
            ulong memory = BinaryPrimitives.ReadUInt64LittleEndian(p[40..]);
            if (memory > ulong.MaxValue - address) return Invalid();
            var range = new Range(address, address + memory);
            if (type == GnuRelro)
            {
                relro.Add(range);
                continue;
            }

            loads++;
            ulong offset = BinaryPrimitives.ReadUInt64LittleEndian(p[8..]);
            ulong alignment = BinaryPrimitives.ReadUInt64LittleEndian(p[48..]);
            if (alignment < Page || (alignment & (alignment - 1)) != 0 ||
                offset % alignment != address % alignment) aligned = false;
            if ((BinaryPrimitives.ReadUInt32LittleEndian(p[4..]) & Write) != 0 && memory != 0)
                writable.Add(range);
        }

        // Android page-size guide, RELRO example 4. A non-aligned end must
        // terminate its containing writable LOAD exactly. Also exclude any
        // other writable mapping intersecting the rest of the rounded page.
        // Inspect all headers first, since RELRO can precede LOAD in the table.
        bool rawEnds = true, layout = true;
        int isolatedEnds = 0;
        foreach (var protection in relro)
        {
            ulong remainder = protection.End % Page;
            if (remainder == 0) continue;
            rawEnds = false;
            ulong padding = Page - remainder;
            if (protection.Start == protection.End || protection.End > ulong.MaxValue - padding ||
                !writable.Any(w => w.Start <= protection.Start && w.End == protection.End) ||
                writable.Any(w => w.Start < protection.End + padding && w.End > protection.End))
                layout = false;
            else
                isolatedEnds++;
        }
        return new(true, loads, loads != 0 && aligned, relro.Count, rawEnds, isolatedEnds, layout);
    }

    public static int Inspect(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var native = archive.Entries.Where(e => e.FullName.EndsWith(".so", StringComparison.Ordinal) &&
            (e.FullName.Contains("/arm64-v8a/", StringComparison.Ordinal) ||
             e.FullName.Contains("/x86_64/", StringComparison.Ordinal)))
            .Select(e =>
            {
                using var stream = e.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                var report = AnalyzeElf64(memory.GetBuffer().AsSpan(0, (int)memory.Length));
                return new { entry = e.FullName, elf16KiBAligned = report.StrictAligned, report };
            }).ToArray();
        bool aligned = native.Length > 0 && native.All(x => x.elf16KiBAligned);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            artifact = Path.GetFullPath(path), native, elf16KiBAligned = aligned,
            load16KiBAligned = native.Length > 0 && native.All(x => x.report.Load16KiBAligned),
            relroLayout16KiBCompatible = native.Length > 0 && native.All(x => x.report.RelroLayout16KiBCompatible),
            androidStatic16KiBCompatible = native.Length > 0 && native.All(x => x.report.AndroidStatic16KiBCompatible),
            zipAlignmentVerified = false, device16KiBTested = false, playAcceptanceVerified = false
        }, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        return aligned ? 0 : 1;
    }
}
