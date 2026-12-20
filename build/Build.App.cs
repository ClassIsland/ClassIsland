using System;
using System.IO;
using System.Linq;
using Microsoft.Build.Tasks;
using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.DotNet;
using Serilog;
using static Nuke.Common.EnvironmentInfo;
using static Nuke.Common.IO.PathConstruction;
using static Nuke.Common.Tools.DotNet.DotNetTasks;

partial class Build
{
    string RuntimeIdentifier = "";
    string RuntimeIdentifiers = "";
    AbsolutePath AppPublishArtifactPath;
    bool IsSecretFilled = false;
    bool IsMacOsUniversal => OsName == "macos" && Arch == "universal";
    AbsolutePath MacOsMergedAppBundlePath;
    AbsolutePath MacOsUniversalZipArtifactPath => AppOutputPath / $"out_{BuildName}_{OsName}_{Arch}_{BuildType}_zip.zip";
    AbsolutePath MacOsUniversalDmgArtifactPath => AppOutputPath / $"out_{BuildName}_{OsName}_{Arch}_{BuildType}_dmg.dmg";
    
    Target RestoreDesktopApp => _ => _
        .Before(CompileApp)
        .DependsOn(GenerateMetadata)
        .Executes(() =>
        {
            DotNetRestore(s =>
            {
                s = s
                    .SetProjectFile(DesktopAppEntryProject)
                    .SetProperty("PublishBuilding", true)
                    .SetProperty("PublishPlatform", OsName)
                    .SetProperty("ClassIsland_PlatformTarget", Arch);
                return IsMacOsUniversal
                    ? s.SetProperty("ClassIsland_MacOSUniversal", true)
                    : s.SetProperty("RuntimeIdentifier", RuntimeIdentifier);
            });
        });
    
    Target CleanDesktopApp => _ => _
        .Before(CompileApp)
        .DependsOn(CleanOutputDir)
        .DependsOn(GenerateMetadata)
        .DependsOn(RestoreDesktopApp)
        .Executes(() =>
        {
            DotNetClean(s =>
            {
                s = s
                    .SetProject(DesktopAppEntryProject)
                    .SetProperty("PublishBuilding", true)
                    .SetProperty("PublishPlatform", OsName)
                    .SetProperty("ClassIsland_PlatformTarget", Arch);
                return IsMacOsUniversal
                    ? s.SetProperty("ClassIsland_MacOSUniversal", true)
                    : s.SetProperty("RuntimeIdentifier", RuntimeIdentifier);
            });
        });


    Target GenerateSecrets => t => t
        .Executes(() =>
        {
            var content = 
               $$""""
                 namespace ClassIsland.Services.SpeechService{
                     public static partial class GptSovitsSecrets
                     {
                         public const string PrivateKey = 
                 """
                 {{ApiSigningKey}}
                 """;
                     
                         public const string PrivateKeyPassPhrase = 
                 """
                 {{ApiSigningKeyPs}}
                 """;
                     
                         public const bool IsSecretsFilled = {{IsSecretFilled.ToString().ToLower()}};
                     }
                 }
                 """";
            File.WriteAllText(AppSecretsPath, content);
        });
    
    Target CompileApp => t => t
        .DependsOn(GenerateSecrets)
        .DependsOn(GenerateMetadata)
        .DependsOn(CleanDesktopApp)
        .Executes(() =>
        {
            var createDeb = Package == "deb";
            var isSelfContained = BuildType == "selfContained";
            DotNetPublish(s =>
            {
                s = s
                    .SetProject(DesktopAppEntryProject)
                    .SetConfiguration(Configuration)
                    .SetProperty("PublishBuilding", true)
                    .SetProperty("PublishPlatform", OsName)
                    .SetProperty("ClassIsland_PlatformTarget", Arch)
                    .SetProperty("SelfContained", isSelfContained)
                    .SetProperty("ClassIsland_SelfContained", isSelfContained)
                    .SetProperty("PublishDir", IsMacOsUniversal || Package == "pkg" ? AppOutputPath : AppPublishPath)
                    .SetProperty("DebUOSOutputFilePath", AppOutputPath / PublishArtifactName + ".deb")
                    .SetProperty("UOSDebVersion", AppVersion)
                    .SetProperty("ApplicationVersion", AppVersion)
                    .SetProperty("ApplicationDisplayVersion", AppVersion)
                    .SetProperty("AutoCreateDebUOSAfterPublish", createDeb);
                return IsMacOsUniversal
                    ? s.SetProperty("ClassIsland_MacOSUniversal", true)
                        .SetProperty("CreatePackage", false)
                    : s.SetProperty("RuntimeIdentifier", RuntimeIdentifier);
            });
            if (Package == "pkg")
            {
                File.Move(Directory.GetFiles(AppOutputPath).First(x => Path.GetExtension(x) == ".pkg"),
                    AppOutputPath / PublishArtifactName + ".pkg");
            }
            if (IsMacOsUniversal)
            {
                MacOsMergedAppBundlePath = FindMacOsMergedAppBundle();
            }
        });

    Target GenerateAppZipArchive => _ => _
        .Produces(AppPublishArtifactPath)
        .DependsOn(CompileApp)
        .OnlyWhenDynamic(() => Package != "deb" && Package != "pkg" && !IsMacOsUniversal)
        .Executes(() =>
        {
            AppPublishPath.ZipTo(AppPublishArtifactPath);
        });

    Target GenerateMacOsUniversalZip => _ => _
        .Produces(MacOsUniversalZipArtifactPath)
        .DependsOn(CompileApp)
        .OnlyWhenDynamic(() => IsMacOsUniversal)
        .Executes(() =>
        {
            var appBundle = EnsureMacOsUniversalAppBundle();
            if (File.Exists(MacOsUniversalZipArtifactPath))
            {
                File.Delete(MacOsUniversalZipArtifactPath);
            }
            ProcessTasks.StartProcess("/usr/bin/ditto",
                    $"-c -k --sequesterRsrc --keepParent \"{appBundle}\" \"{MacOsUniversalZipArtifactPath}\"")
                .AssertZeroExitCode();
        });

    Target GenerateMacOsUniversalDmg => _ => _
        .Produces(MacOsUniversalDmgArtifactPath)
        .DependsOn(CompileApp)
        .OnlyWhenDynamic(() => IsMacOsUniversal)
        .Executes(() =>
        {
            var appBundle = EnsureMacOsUniversalAppBundle();
            var stagingPath = AppOutputPath / "dmg-staging";
            if (Directory.Exists(stagingPath))
            {
                Directory.Delete(stagingPath, true);
            }
            if (File.Exists(MacOsUniversalDmgArtifactPath))
            {
                File.Delete(MacOsUniversalDmgArtifactPath);
            }

            Directory.CreateDirectory(stagingPath);
            try
            {
                ProcessTasks.StartProcess("/usr/bin/ditto",
                        $"\"{appBundle}\" \"{stagingPath / Path.GetFileName(appBundle.ToString())}\"")
                    .AssertZeroExitCode();
                File.CreateSymbolicLink(stagingPath / "Applications", "/Applications");
                ProcessTasks.StartProcess("/usr/bin/hdiutil",
                        $"create -volname \"ClassIsland\" -srcfolder \"{stagingPath}\" -ov -format UDZO \"{MacOsUniversalDmgArtifactPath}\"")
                    .AssertZeroExitCode();
            }
            finally
            {
                if (Directory.Exists(stagingPath))
                {
                    Directory.Delete(stagingPath, true);
                }
            }
        });

    AbsolutePath EnsureMacOsUniversalAppBundle()
    {
        if (MacOsMergedAppBundlePath == null || !Directory.Exists(MacOsMergedAppBundlePath))
        {
            MacOsMergedAppBundlePath = FindMacOsMergedAppBundle();
        }

        ValidateMacOsUniversalAppBundle(MacOsMergedAppBundlePath);
        return MacOsMergedAppBundlePath;
    }

    AbsolutePath FindMacOsMergedAppBundle()
    {
        var binPath = (RootDirectory / "ClassIsland.Desktop" / "bin" / Configuration.ToString()).ToString();
        if (!Directory.Exists(binPath))
        {
            throw new InvalidOperationException($"找不到 macOS 构建输出目录：{binPath}");
        }

        var appBundles = Directory.EnumerateDirectories(binPath, "ClassIsland.Desktop.app", SearchOption.AllDirectories)
            .Where(x => !x.Split(Path.DirectorySeparatorChar)
                .Any(part => part.StartsWith("osx-", StringComparison.Ordinal)))
            .OrderBy(x => x.Length)
            .ToList();
        if (appBundles.Count == 0)
        {
            throw new InvalidOperationException($"找不到已合并的 macOS 应用包，搜索目录：{binPath}");
        }
        if (appBundles.Count > 1)
        {
            Log.Warning("找到多个 macOS 应用包，使用路径最短的一个：{Paths}", appBundles);
        }

        Log.Information("macOS 合并应用包路径：{Path}", appBundles[0]);
        return appBundles[0];
    }

    static void ValidateMacOsUniversalAppBundle(AbsolutePath appBundle)
    {
        var executable = appBundle / "Contents" / "MacOS" / "ClassIsland.Desktop";
        var archs = ProcessTasks.StartProcess("/usr/bin/lipo", $"-archs \"{executable}\"", logOutput: false)
            .AssertZeroExitCode()
            .Output
            .StdToText()
            .Trim();
        if (!archs.Contains("x86_64") || !archs.Contains("arm64"))
        {
            throw new InvalidOperationException($"macOS 应用包不是通用二进制（架构：{archs}）：{appBundle}");
        }

        Log.Information("macOS 应用包架构：{Archs}", archs);
    }

    Target PostCleanup => _ => _
        .After(CompileApp)
        .DependsOn(GenerateSecrets)
        .AssuredAfterFailure()
        .Executes(() =>
        {
            if (File.Exists(AppSecretsPath))
            {
                File.Delete(AppSecretsPath);
            }
        });

    Target PublishApp => _ => _
        .DependsOn(CompileApp)
        .DependsOn(GenerateAppZipArchive)
        .DependsOn(GenerateMacOsUniversalZip)
        .DependsOn(GenerateMacOsUniversalDmg)
        .DependsOn(PostCleanup);
    
    
}
