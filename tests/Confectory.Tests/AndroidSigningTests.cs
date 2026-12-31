using Confectory.AndroidExport;
namespace Confectory.Tests;
public sealed class AndroidSigningTests : TestCase
{
    public void test_native_alignment_gate_rejects_4k_and_relro_tail_even_with_16k_load_alignment()
    {
        byte[] elf=new byte[176];elf[0]=0x7f;elf[1]=(byte)'E';elf[2]=(byte)'L';elf[3]=(byte)'F';elf[4]=2;elf[5]=1;
        void U64(int p,ulong v)=>System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(elf.AsSpan(p,8),v);
        U64(32,64);elf[54]=56;elf[56]=2;elf[64]=1;U64(64+48,16384);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(elf.AsSpan(120,4),0x6474e552);U64(120+16,16384);U64(120+40,16384);
        True(NativePackageInspection.Elf64Aligned(elf));U64(64+48,4096);True(!NativePackageInspection.Elf64Aligned(elf));
        U64(64+48,16384);U64(120+40,4096);True(!NativePackageInspection.Elf64Aligned(elf));
        True(!NativePackageInspection.Elf64Aligned(elf[..80]));
    }
    public void test_android_relro_layout_distinguishes_isolated_end_from_writable_tail()
    {
        // Android's isolated RELRO layout: 0x4680 + 0x980 = 0x5000.
        byte[] elf = new byte[64 + 3 * 56];
        "\u007fELF"u8.CopyTo(elf);
        elf[4] = 2; elf[5] = 1; elf[32] = 64; elf[54] = 56; elf[56] = 3;
        void Header(int index, uint type, uint flags, ulong address, ulong memory, ulong alignment)
        {
            var p = elf.AsSpan(64 + index * 56, 56);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(p, type);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(p[4..], flags);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(p[8..], address % 16384);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(p[16..], address);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(p[40..], memory);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(p[48..], alignment);
        }
        const uint relro = 0x6474e552;
        Header(0, relro, 4, 0x4680, 0x980, 1); // before LOAD
        Header(1, 1, 6, 0x4680, 0x980, 16384);
        Header(2, 1, 6, 0x8000, 0x100, 16384);
        var result = NativePackageInspection.AnalyzeElf64(elf);
        True(result.Load16KiBAligned && result.AndroidStatic16KiBCompatible);
        True(!result.RelroEnds16KiBAligned && !NativePackageInspection.Elf64Aligned(elf));
        Equal(1, result.UnalignedEndsAtLoadEnd);
        Header(1, 1, 6, 0x4680, 0x981, 16384); // one writable byte after RELRO
        result = NativePackageInspection.AnalyzeElf64(elf);
        True(result.Load16KiBAligned && !result.RelroLayout16KiBCompatible);
        Header(1, 1, 6, 0x4680, 0x980, 16384);
        Header(2, 1, 6, 0x7fff, 0x100, 16384); // another writable LOAD in tail
        True(!NativePackageInspection.AnalyzeElf64(elf).AndroidStatic16KiBCompatible);
        Header(2, 1, 6, 0x8000, 0x100, 4096);
        result = NativePackageInspection.AnalyzeElf64(elf);
        True(result.RelroLayout16KiBCompatible && !result.Load16KiBAligned && !result.AndroidStatic16KiBCompatible);
        Header(2, 1, 6, 0x8000, 0x100, 16384);
        elf[64 + 2 * 56 + 8] = 1;
        True(!NativePackageInspection.AnalyzeElf64(elf).Load16KiBAligned);
        Header(2, 1, 6, 0x8000, 0x100, 16384);
        Header(0, relro, 4, 0x467f, 0x981, 1); // end alone does not prove containment
        True(!NativePackageInspection.AnalyzeElf64(elf).RelroLayout16KiBCompatible);
        Header(0, relro, 4, ulong.MaxValue - 1, 2, 1);
        True(!NativePackageInspection.AnalyzeElf64(elf).HeaderTableValid);
        Header(0, relro, 4, 0x4680, 0x3980, 1);
        Header(1, 1, 6, 0x4680, 0x3980, 16384);
        result = NativePackageInspection.AnalyzeElf64(elf);
        True(result.StrictAligned && result.AndroidStatic16KiBCompatible);
        Header(0, 0, 0, 0, 0, 0);
        result = NativePackageInspection.AnalyzeElf64(elf);
        True(result.RelroCount == 0 && result.AndroidStatic16KiBCompatible);
        True(!NativePackageInspection.AnalyzeElf64(elf[..100]).AndroidStatic16KiBCompatible);
    }

    public void test_android_package_reports_static_and_strict_checks_independently()
    {
        const string relative = "base/lib/arm64-v8a/test.so";
        string exporter = Path.Combine(Fixture.Repo, "targets", "android-export", "bin",
            "Release", "net10.0", "Confectory.AndroidExport.dll");
        string package = Path.Combine(f.Root, "layout.aab");
        byte[] elf = new byte[176];
        "\u007fELF"u8.CopyTo(elf);
        elf[4] = 2; elf[5] = 1; elf[32] = 64; elf[54] = 56; elf[56] = 2;
        elf[64] = 1; elf[68] = 6;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(elf.AsSpan(64 + 48), 16384);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(elf.AsSpan(120), 0x6474e552);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(elf.AsSpan(120 + 40), 4096);
        foreach (bool tail in new[] { false, true })
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(elf.AsSpan(64 + 40), tail ? 4097UL : 4096UL);
            using (var archive = System.IO.Compression.ZipFile.Open(package, System.IO.Compression.ZipArchiveMode.Create))
            using (var stream = archive.CreateEntry(relative).Open()) stream.Write(elf);
            var run = Confectory.Core.Processes.Run([Confectory.Core.Processes.DotNet(), exporter, "--inspect-package", package]);
            Equal(1, run.ExitCode);
            var report = System.Text.Json.Nodes.JsonNode.Parse(run.Stdout)!;
            True(report["load16KiBAligned"]!.GetValue<bool>());
            True(!report["elf16KiBAligned"]!.GetValue<bool>());
            Equal(!tail, report["androidStatic16KiBCompatible"]!.GetValue<bool>());
            Equal(!tail, report["relroLayout16KiBCompatible"]!.GetValue<bool>());
            True(!report["zipAlignmentVerified"]!.GetValue<bool>() && !report["device16KiBTested"]!.GetValue<bool>()
                && !report["playAcceptanceVerified"]!.GetValue<bool>());
            File.Delete(package);
        }
    }

    public void test_signing_arguments_keep_passwords_in_child_environment_without_shell_or_files()
    {
        const string store="fake store sentinel & \";$()",key="fake key sentinel 한글";
        foreach(string format in new[]{"apk","aab"})
        {
            var command=LocalSigning.SigningCommand(format,"local signer","unsigned "+format,"signed "+format,"local selected key","upload",store,key);
            True(!command.UseShellExecute);True(command.RedirectStandardInput);True(command.RedirectStandardError);
            True(!command.ArgumentList.Any(x=>x.Contains(store)||x.Contains(key)));
            Equal(store,command.Environment[LocalSigning.StoreVariable]);Equal(key,command.Environment[LocalSigning.KeyVariable]);
            True(Environment.GetEnvironmentVariable(LocalSigning.StoreVariable)!=store);
            True(command.ArgumentList.Contains(format=="aab"?"-storepass:env":"env:"+LocalSigning.StoreVariable));
            True(!command.ArgumentList.Contains("-storepass"));True(!command.ArgumentList.Any(x=>x.StartsWith("pass:")));
        }
        bool refused=false;try{LocalSigning.SigningCommand("aab","tool","in","out","key","-option",store,key);}catch(ArgumentException){refused=true;}True(refused);
        // This gate creates no key and invokes no real signer.
    }
}
