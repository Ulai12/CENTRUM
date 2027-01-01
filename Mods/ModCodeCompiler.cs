using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Centrum.Mods;

public enum CppCompilerKind
{
    Clang,
    Gcc,
    Msvc
}

public sealed record DetectedCppCompiler(
    CppCompilerKind Kind,
    string ExecutablePath,
    string DisplayName,
    string? WorkingDirectory = null,
    bool IsWindhawkToolchain = false,
    bool IsBundledToolchain = false);

public sealed record CppCompileResult(bool Success, string CompilerName, string OutputLog);

public static class ModCodeCompiler
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public const string DefaultCppTemplate = """
#include <windows.h>

// Point d'entrée du mod CENTRUM (DLL x64).
// Cette DLL utilise le contrat natif CENTRUM, pas l'API Windhawk.
BOOL APIENTRY DllMain(HMODULE hModule, DWORD reason, LPVOID reserved)
{
    switch (reason)
    {
    case DLL_PROCESS_ATTACH:
        DisableThreadLibraryCalls(hModule);
        OutputDebugStringW(L"[CENTRUM Mod] DLL chargee dans le processus cible.\\n");
        break;
    case DLL_PROCESS_DETACH:
        OutputDebugStringW(L"[CENTRUM Mod] DLL dechargee.\\n");
        break;
    }
    return TRUE;
}
""";

    public static DetectedCppCompiler? DetectCompiler()
    {
        // La toolchain CENTRUM est prioritaire et distribuée avec l'application.
        DetectedCppCompiler? bundledCompiler = FindBundledCompiler();
        if (bundledCompiler is not null)
            return bundledCompiler;

        // Windhawk expose son toolchain sous <Windhawk>\\Compiler\\bin.
        // WINDHAWK_COMPILER_PATH est défini par Windhawk pour ses processus éditeur.
        DetectedCppCompiler? windhawkCompiler = FindWindhawkCompiler();
        if (windhawkCompiler is not null)
            return windhawkCompiler;

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        string? clang = FindExecutable("clang++.exe",
            Path.Combine(programFiles, "LLVM", "bin", "clang++.exe"),
            Path.Combine(programFilesX86, "LLVM", "bin", "clang++.exe"));
        if (clang is not null)
            return new DetectedCppCompiler(CppCompilerKind.Clang, clang, "LLVM Clang++");

        string? gpp = FindExecutable("g++.exe",
            @"C:\msys64\ucrt64\bin\g++.exe",
            @"C:\msys64\mingw64\bin\g++.exe");
        if (gpp is not null)
            return new DetectedCppCompiler(CppCompilerKind.Gcc, gpp, "MinGW G++");

        string? cl = FindExecutable("cl.exe");
        if (cl is not null)
            return new DetectedCppCompiler(CppCompilerKind.Msvc, cl, "MSVC cl.exe");

        return null;
    }

    private static DetectedCppCompiler? FindBundledCompiler()
    {
        string compilerRoot = Path.Combine(AppContext.BaseDirectory, "Tools", "Compiler");
        string executable = Path.Combine(compilerRoot, "bin", "clang++.exe");
        if (!File.Exists(executable))
            return null;

        return new DetectedCppCompiler(
            CppCompilerKind.Clang,
            executable,
            "CENTRUM C++ Compiler (LLVM-MinGW)",
            compilerRoot,
            IsBundledToolchain: true);
    }

    private static DetectedCppCompiler? FindWindhawkCompiler()
    {
        var roots = new List<string>();

        // WINDHAWK_COMPILER_PATH peut désigner le dossier racine ou le binaire.
        string? configuredRoot = Environment.GetEnvironmentVariable("WINDHAWK_COMPILER_PATH");
        if (!string.IsNullOrWhiteSpace(configuredRoot))
        {
            string normalized = Environment.ExpandEnvironmentVariables(configuredRoot.Trim().Trim('"'));
            if (File.Exists(normalized) &&
                (Path.GetFileName(normalized).Equals("g++.exe", StringComparison.OrdinalIgnoreCase) ||
                 Path.GetFileName(normalized).Equals("clang++.exe", StringComparison.OrdinalIgnoreCase)))
                return CreateWindhawkCompiler(normalized);

            roots.Add(normalized);
        }

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(programFiles))
            roots.Add(Path.Combine(programFiles, "Windhawk", "Compiler"));
        if (!string.IsNullOrWhiteSpace(programFilesX86))
            roots.Add(Path.Combine(programFilesX86, "Windhawk", "Compiler"));

        foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                string bin = Path.Combine(root, "bin");
                // Windhawk utilise le toolchain LLVM/MinGW et expose g++.exe.
                foreach (string name in new[] { "g++.exe", "clang++.exe" })
                {
                    string executable = Path.Combine(bin, name);
                    if (File.Exists(executable))
                        return CreateWindhawkCompiler(executable);
                }
            }
            catch (ArgumentException)
            {
                // Une variable mal formée ne bloque pas les autres chemins.
            }
        }

        return null;
    }

    private static DetectedCppCompiler CreateWindhawkCompiler(string executable)
    {
        string binDirectory = Path.GetDirectoryName(executable)!;
        string compilerRoot = Directory.GetParent(binDirectory)?.FullName ?? binDirectory;
        CppCompilerKind kind = Path.GetFileName(executable).Equals("g++.exe", StringComparison.OrdinalIgnoreCase)
            ? CppCompilerKind.Gcc
            : CppCompilerKind.Clang;

        return new DetectedCppCompiler(
            kind,
            executable,
            "Windhawk LLVM/MinGW (toolchain intégrée)",
            compilerRoot,
            IsWindhawkToolchain: true);
    }

    private static string? FindExecutable(string fileName, params string[] extraCandidates)
    {
        foreach (string candidate in extraCandidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                return candidate;
        }

        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv)) return null;

        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                string full = Path.Combine(dir, fileName);
                if (File.Exists(full)) return full;
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    public static async Task<CppCompileResult> CompileToDllAsync(
        string sourcePath,
        string outputDllPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            return new CppCompileResult(false, "Validation", "Le fichier source C++ est introuvable.");

        if (string.IsNullOrWhiteSpace(outputDllPath))
            return new CppCompileResult(false, "Validation", "Le chemin de sortie DLL est invalide.");

        string fullSourcePath;
        string fullOutputPath;
        try
        {
            fullSourcePath = Path.GetFullPath(sourcePath);
            fullOutputPath = Path.GetFullPath(outputDllPath);
            string? outputDirectory = Path.GetDirectoryName(fullOutputPath);
            if (string.IsNullOrWhiteSpace(outputDirectory))
                return new CppCompileResult(false, "Validation", "Le dossier de sortie DLL est invalide.");
            Directory.CreateDirectory(outputDirectory);

            // Évite qu'une ancienne DLL soit prise à tort pour le résultat de cette compilation.
            if (File.Exists(fullOutputPath))
                File.Delete(fullOutputPath);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new CppCompileResult(false, "Préparation", ex.Message);
        }

        DetectedCppCompiler? compiler = DetectCompiler();
        if (compiler is null)
        {
            return new CppCompileResult(
                false,
                "Aucun compilateur",
                "Aucun compilateur C++ détecté. CENTRUM recherche la toolchain Windhawk, puis LLVM, MinGW et MSVC. Vérifiez que les outils de développement Windhawk sont installés ou configurez un compilateur C++ x64.");
        }

        var startInfo = new ProcessStartInfo(compiler.ExecutablePath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = compiler.WorkingDirectory
                ?? Path.GetDirectoryName(fullSourcePath)!
        };

        if (compiler.IsWindhawkToolchain || compiler.IsBundledToolchain)
        {
            string compilerBin = Path.GetDirectoryName(compiler.ExecutablePath)!;
            string currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            startInfo.Environment["PATH"] = string.IsNullOrEmpty(currentPath)
                ? compilerBin
                : compilerBin + Path.PathSeparator + currentPath;
        }

        switch (compiler.Kind)
        {
            case CppCompilerKind.Clang when compiler.IsBundledToolchain:
                // llvm-mingw embarque Clang, le runtime MinGW-w64 et les bibliothèques Windows.
                // Le compilateur fonctionne depuis le répertoire Tools/Compiler sans installation externe.
                startInfo.ArgumentList.Add("-std=c++23");
                startInfo.ArgumentList.Add("--target=x86_64-w64-windows-gnu");
                startInfo.ArgumentList.Add("-DUNICODE");
                startInfo.ArgumentList.Add("-D_UNICODE");
                startInfo.ArgumentList.Add("-DWIN32_LEAN_AND_MEAN");
                startInfo.ArgumentList.Add("-D_WIN32_WINNT=0x0A00");
                startInfo.ArgumentList.Add("-shared");
                startInfo.ArgumentList.Add("-O2");
                startInfo.ArgumentList.Add(fullSourcePath);
                startInfo.ArgumentList.Add("-o");
                startInfo.ArgumentList.Add(fullOutputPath);
                startInfo.ArgumentList.Add("-luser32");
                startInfo.ArgumentList.Add("-lkernel32");
                break;

            case CppCompilerKind.Clang when compiler.IsWindhawkToolchain:
                // La toolchain Windhawk est une distribution Clang/MinGW autonome.
                // On fixe explicitement la cible GNU x64 et le répertoire racine pour
                // que clang trouve ses headers, runtimes et binutils embarqués.
                startInfo.ArgumentList.Add("-std=c++23");
                startInfo.ArgumentList.Add("-target");
                startInfo.ArgumentList.Add("x86_64-w64-mingw32");
                startInfo.ArgumentList.Add("-DUNICODE");
                startInfo.ArgumentList.Add("-D_UNICODE");
                startInfo.ArgumentList.Add("-DWIN32_LEAN_AND_MEAN");
                startInfo.ArgumentList.Add("-D_WIN32_WINNT=0x0A00");
                startInfo.ArgumentList.Add("-shared");
                startInfo.ArgumentList.Add("-O2");
                startInfo.ArgumentList.Add(fullSourcePath);
                startInfo.ArgumentList.Add("-o");
                startInfo.ArgumentList.Add(fullOutputPath);
                startInfo.ArgumentList.Add("-luser32");
                startInfo.ArgumentList.Add("-lkernel32");
                break;

            case CppCompilerKind.Clang:
                startInfo.ArgumentList.Add("-shared");
                startInfo.ArgumentList.Add("-O2");
                startInfo.ArgumentList.Add("-m64");
                startInfo.ArgumentList.Add(sourcePath);
                startInfo.ArgumentList.Add("-o");
                startInfo.ArgumentList.Add(outputDllPath);
                startInfo.ArgumentList.Add("-luser32");
                startInfo.ArgumentList.Add("-lkernel32");
                break;

            case CppCompilerKind.Gcc when compiler.IsWindhawkToolchain:
                startInfo.ArgumentList.Add("-std=c++23");
                startInfo.ArgumentList.Add("-O2");
                startInfo.ArgumentList.Add("-shared");
                startInfo.ArgumentList.Add("-DUNICODE");
                startInfo.ArgumentList.Add("-D_UNICODE");
                startInfo.ArgumentList.Add("-DWIN32_LEAN_AND_MEAN");
                startInfo.ArgumentList.Add("-D_WIN32_WINNT=0x0A00");
                startInfo.ArgumentList.Add("-target");
                startInfo.ArgumentList.Add("x86_64-w64-mingw32");
                startInfo.ArgumentList.Add(sourcePath);
                startInfo.ArgumentList.Add("-o");
                startInfo.ArgumentList.Add(outputDllPath);
                startInfo.ArgumentList.Add("-luser32");
                startInfo.ArgumentList.Add("-lkernel32");
                break;

            case CppCompilerKind.Gcc:
                startInfo.ArgumentList.Add("-shared");
                startInfo.ArgumentList.Add("-O2");
                startInfo.ArgumentList.Add("-m64");
                startInfo.ArgumentList.Add("-static-libgcc");
                startInfo.ArgumentList.Add("-static-libstdc++");
                startInfo.ArgumentList.Add(sourcePath);
                startInfo.ArgumentList.Add("-o");
                startInfo.ArgumentList.Add(outputDllPath);
                startInfo.ArgumentList.Add("-luser32");
                startInfo.ArgumentList.Add("-lkernel32");
                break;

            case CppCompilerKind.Msvc:
                startInfo.ArgumentList.Add("/nologo");
                startInfo.ArgumentList.Add("/LD");
                startInfo.ArgumentList.Add("/O2");
                startInfo.ArgumentList.Add(sourcePath);
                startInfo.ArgumentList.Add($"/Fe:{fullOutputPath}");
                startInfo.ArgumentList.Add("user32.lib");
                startInfo.ArgumentList.Add("kernel32.lib");
                break;
        }

        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Le compilateur n'a pas démarré.");

            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            Task<string> stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            string output = (await stdoutTask + Environment.NewLine + await stderrTask).Trim();
            if (process.ExitCode != 0 || !File.Exists(fullOutputPath))
                return new CppCompileResult(false, compiler.DisplayName, string.IsNullOrWhiteSpace(output) ? $"Code de sortie {process.ExitCode}." : output);

            if (!ModDllInjector.Is64BitDll(fullOutputPath))
                return new CppCompileResult(false, compiler.DisplayName, "La DLL compilée n'est pas une DLL x64 valide.");

            return new CppCompileResult(true, compiler.DisplayName, string.IsNullOrWhiteSpace(output) ? "Compilation x64 réussie." : output);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            return new CppCompileResult(false, compiler.DisplayName, ex.Message);
        }
    }

    public static async Task<(bool Success, NativeModDescriptor? Mod, CppCompileResult CompileResult)> SaveAndCompileModAsync(
        string? existingId,
        string name,
        string sourceCode,
        IReadOnlyList<string> targetProcesses,
        CancellationToken cancellationToken = default)
    {
        string cleanName = string.IsNullOrWhiteSpace(name) ? "MonModCpp" : name.Trim();
        string modId = !string.IsNullOrWhiteSpace(existingId)
            ? existingId
            : SanitizeId($"cpp.{cleanName}");

        string root = NativeModManager.GetInstallRoot();
        string modDir = Path.Combine(root, modId);
        Directory.CreateDirectory(modDir);

        string sourceFile = "source.cpp";
        string dllFile = $"{SanitizeFileName(cleanName)}.dll";
        string sourcePath = Path.Combine(modDir, sourceFile);
        string dllPath = Path.Combine(modDir, dllFile);

        await File.WriteAllTextAsync(sourcePath, sourceCode, new UTF8Encoding(false), cancellationToken);

        CppCompileResult compileResult = await CompileToDllAsync(sourcePath, dllPath, cancellationToken);
        if (!compileResult.Success)
            return (false, null, compileResult);

        // Ne décharge l'ancienne version qu'après une compilation validée :
        // une erreur de compilation ne doit pas interrompre un mod déjà fonctionnel.
        if (!string.IsNullOrWhiteSpace(existingId))
            NativeModManager.EjectMod(modId);

        byte[] bytes = await File.ReadAllBytesAsync(dllPath, cancellationToken);
        string sha256 = Convert.ToHexString(SHA256.HashData(bytes));

        var descriptor = new NativeModDescriptor
        {
            Id = modId,
            Name = cleanName,
            Version = "1.0.0",
            Publisher = "Local (C++)",
            Summary = $"Compilé avec {compileResult.CompilerName}",
            DllRelativePath = dllFile,
            SourceRelativePath = sourceFile,
            Sha256 = sha256,
            TargetProcesses = NativeModManager.NormalizeTargets(targetProcesses),
            InstalledAtUtc = DateTimeOffset.UtcNow
        };

        await File.WriteAllTextAsync(
            Path.Combine(modDir, NativeModManager.DescriptorFileName),
            JsonSerializer.Serialize(descriptor, JsonOptions),
            cancellationToken);

        ModLifecycleStore.SetEnabled(modId, true);
        return (true, descriptor, compileResult);
    }

    private static string SanitizeId(string raw)
    {
        string clean = Regex.Replace(raw.Trim().ToLowerInvariant(), @"[^a-z0-9._-]", "-");
        return clean.Length >= 3 ? clean[..Math.Min(clean.Length, 120)] : $"cpp-{Guid.NewGuid():N}"[..12];
    }

    private static string SanitizeFileName(string raw)
    {
        string clean = Regex.Replace(raw.Trim(), @"[^A-Za-z0-9._-]", "_");
        return string.IsNullOrWhiteSpace(clean) ? "CentrumMod" : clean;
    }
}
