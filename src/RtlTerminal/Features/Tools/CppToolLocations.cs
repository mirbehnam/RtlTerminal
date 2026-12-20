using System.IO;

namespace RtlTerminal.Tools;

internal static class CppToolLocations
{
    // Bounded install roots, not a recursive disk scan. Only requested tools are probed.
    internal static string[] Directories(string id, string programFiles, string programFiles86, string local, string home, string systemDrive)
    {
        var paths = new List<string>();
        if (id is "clang" or "clang-c")
        {
            paths.AddRange(new[] { Path.Combine(programFiles, "LLVM", "bin"), Path.Combine(programFiles86, "LLVM", "bin"),
                Path.Combine(local, "Programs", "LLVM", "bin"), Path.Combine(home, "scoop", "apps", "llvm", "current", "bin") });
            foreach (var edition in new[] { "Community", "Professional", "Enterprise", "BuildTools" })
            {
                paths.Add(Path.Combine(programFiles, "Microsoft Visual Studio", "2022", edition, "VC", "Tools", "Llvm", "x64", "bin"));
                paths.Add(Path.Combine(programFiles86, "Microsoft Visual Studio", "2019", edition, "VC", "Tools", "Llvm", "bin"));
            }
        }
        if (id is "gpp" or "gcc" or "clang" or "clang-c" or "cmake" or "ninja")
        {
            foreach (var root in new[] { Path.Combine(systemDrive, "msys64"), Path.Combine(local, "Programs", "msys64"),
                Path.Combine(home, "scoop", "apps", "msys2", "current") })
                foreach (var variant in new[] { "ucrt64", "mingw64", "clang64" }) paths.Add(Path.Combine(root, variant, "bin"));
        }
        if (id is "gpp" or "gcc")
            paths.AddRange(new[] { Path.Combine(systemDrive, "MinGW", "bin"), Path.Combine(systemDrive, "mingw64", "bin"),
                Path.Combine(programFiles, "mingw64", "bin"), Path.Combine(home, "scoop", "apps", "mingw", "current", "bin"),
                Path.Combine(home, "scoop", "apps", "gcc", "current", "bin") });
        if (id == "cmake") paths.AddRange(new[] { Path.Combine(programFiles, "CMake", "bin"), Path.Combine(local, "Programs", "CMake", "bin"),
            Path.Combine(home, "scoop", "apps", "cmake", "current", "bin") });
        if (id == "ninja") paths.Add(Path.Combine(home, "scoop", "apps", "ninja", "current"));
        if (id is "cmake" or "ninja")
            foreach (var edition in new[] { "Community", "Professional", "Enterprise", "BuildTools" })
            {
                var root = Path.Combine(programFiles, "Microsoft Visual Studio", "2022", edition, "Common7", "IDE", "CommonExtensions", "Microsoft", "CMake");
                paths.Add(id == "cmake" ? Path.Combine(root, "CMake", "bin") : Path.Combine(root, "Ninja"));
            }
        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
