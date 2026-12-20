using System.IO;
using RtlTerminal.AI;
using RtlTerminal.Tools;

internal static partial class Program
{
    private static async Task CheckCppToolDetection()
    {
        var root = Directory.CreateTempSubdirectory("rtl-cpp-tools-").FullName;
        try
        {
            var program = Path.Combine(root, "Program Files");
            var local = Path.Combine(root, "Local"); var home = Path.Combine(root, "Home");
            string[] Locations(string id) => CppToolLocations.Directories(id, program, program + " x86", local, home, root);
            var clang = Path.Combine(program, "LLVM", "bin", "clang++.exe");
            var gpp = Path.Combine(root, "msys64", "ucrt64", "bin", "g++.exe");
            foreach (var path in new[] { clang, gpp })
            { Directory.CreateDirectory(Path.GetDirectoryName(path)!); await File.WriteAllTextAsync(path, "inert fixture, never executed"); }
            var calls = 0;
            var probe = new DoctorToolProbe((exe, arguments, _, _) =>
            {
                calls++;
                if (exe != clang && exe != gpp || !arguments.SequenceEqual(new[] { "--version" })) throw new Exception("Unexpected compiler execution.");
                return Task.FromResult((0, exe == clang ? "clang version 23.1.4" : "g++ (GCC) 16.2.0", false));
            }, () => "", () => "", toolDirectories: Locations);
            var detector = new ToolDetectionService(probe, Path.Combine(root, "cache"), () => "empty-path");
            var clangObservation = await detector.ObserveAsync("clang", "Windows", true, default);
            var gppObservation = await detector.ObserveAsync("gpp", "Windows", true, default);
            if (!clangObservation.Verified || clangObservation.Result.Path != clang || !gppObservation.Verified || gppObservation.Result.Path != gpp || calls != 2)
                throw new Exception("Compiler installed outside PATH was missed.");
            if (!DoctorToolPathRepair.Needed(clangObservation, "") || DoctorToolPathRepair.Needed(clangObservation, Path.GetDirectoryName(clang)!) ||
                DoctorToolPathRepair.Needed(clangObservation with { Stale = true }, "") ||
                DoctorToolPathRepair.Needed(clangObservation with { Result = clangObservation.Result with { Runnable = false } }, ""))
                throw new Exception("PATH repair offered for an invalid, stale or already reachable compiler.");
            if (Locations("clang").Length > 64 || !Locations("gpp").Contains(Path.Combine(home, "scoop", "apps", "mingw", "current", "bin")) ||
                ToolRegistry.ForDependency("system-tool/clang")?.Id != "clang" || ToolRegistry.Find("g++")?.Id != "gpp")
                throw new Exception("Bounded compiler roots or compiler identities changed.");
            var repair = DoctorToolPathRepair.Create(ToolRegistry.Find("clang")!, clangObservation, detector).SafeRemediations.Single();
            if (!repair.RequiresElevation || repair.Apply is null) throw new Exception("PATH repair omitted the existing elevated recovery flow.");
            await File.AppendAllTextAsync(clang, "changed");
            try { await repair.Apply(default); throw new Exception("Changed compiler was published to PATH."); }
            catch (IOException) { }
            Console.WriteLine("PASS Clang/GNU C++ outside PATH, bounded LLVM/MSYS2/Scoop discovery, distinct compiler identities, verified PATH action and changed-file refusal (no registry writes)");
        }
        finally { Directory.Delete(root, true); }
    }
}
