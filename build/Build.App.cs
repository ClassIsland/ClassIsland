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
    AbsolutePath AppPublishArtifactPath;
    bool IsSecretFilled = false;
    bool IsMacOsPkg => OsName == "macos" && Package == "pkg";
    AbsolutePath MacOsZipArtifactPath => AppOutputPath / $"out_{BuildName}_{OsName}_{Arch}_{BuildType}_zip.zip";
    AbsolutePath MacOsDmgArtifactPath => AppOutputPath / $"out_{BuildName}_{OsName}_{Arch}_{BuildType}_dmg.dmg";
    
    Target RestoreDesktopApp => _ => _
        .Before(CompileApp)
        .DependsOn(GenerateMetadata)
        .Executes(() =>
        {
            DotNetRestore(s => s
                .SetProjectFile(DesktopAppEntryProject)
                .SetProperty("PublishBuilding", true)
                .SetProperty("PublishPlatform", OsName)
                .SetProperty("RuntimeIdentifier", RuntimeIdentifier)
                .SetProperty("ClassIsland_PlatformTarget", Arch));
        });
    
    Target CleanDesktopApp => _ => _
        .Before(CompileApp)
        .DependsOn(CleanOutputDir)
        .DependsOn(GenerateMetadata)
        .DependsOn(RestoreDesktopApp)
        .Executes(() =>
        {
            DotNetClean(s => s
                .SetProject(DesktopAppEntryProject)
                .SetProperty("PublishBuilding", true)
                .SetProperty("PublishPlatform", OsName)
                .SetProperty("RuntimeIdentifier", RuntimeIdentifier)
                .SetProperty("ClassIsland_PlatformTarget", Arch));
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
            DotNetPublish(s => s
                .SetProject(DesktopAppEntryProject)
                .SetConfiguration(Configuration)
                .SetProperty("PublishBuilding", true)
                .SetProperty("PublishPlatform", OsName)
                .SetProperty("RuntimeIdentifier", RuntimeIdentifier)
                .SetProperty("ClassIsland_PlatformTarget", Arch)
                .SetProperty("SelfContained", isSelfContained)
                .SetProperty("ClassIsland_SelfContained", isSelfContained)
                .SetProperty("PublishDir", Package == "pkg" ? AppOutputPath : AppPublishPath)
                .SetProperty("DebUOSOutputFilePath", AppOutputPath / PublishArtifactName + ".deb")
                .SetProperty("UOSDebVersion", AppVersion)
                .SetProperty("ApplicationVersion", AppVersion)
                .SetProperty("ApplicationDisplayVersion", AppVersion)
                .SetProperty("AutoCreateDebUOSAfterPublish", createDeb));
            if (Package == "pkg")
            {
                File.Move(Directory.GetFiles(AppOutputPath).First(x => Path.GetExtension(x) == ".pkg"),
                    AppOutputPath / PublishArtifactName + ".pkg");
            }
        });

    Target GenerateAppZipArchive => _ => _
        .Produces(AppPublishArtifactPath)
        .DependsOn(CompileApp)
        .OnlyWhenDynamic(() => Package != "deb" && Package != "pkg")
        .Executes(() =>
        {
            AppPublishPath.ZipTo(AppPublishArtifactPath);
        });

    Target GenerateMacOsZip => _ => _
        .Produces(MacOsZipArtifactPath)
        .DependsOn(CompileApp)
        .OnlyWhenDynamic(() => IsMacOsPkg)
        .Executes(() =>
        {
            var appBundle = GetMacOsAppBundlePath();
            if (File.Exists(MacOsZipArtifactPath))
            {
                File.Delete(MacOsZipArtifactPath);
            }
            ProcessTasks.StartProcess("/usr/bin/ditto",
                    $"-c -k --sequesterRsrc --keepParent \"{appBundle}\" \"{MacOsZipArtifactPath}\"")
                .AssertZeroExitCode();
        });

    Target GenerateMacOsDmg => _ => _
        .Produces(MacOsDmgArtifactPath)
        .DependsOn(CompileApp)
        .OnlyWhenDynamic(() => IsMacOsPkg)
        .Executes(() =>
        {
            var appBundle = GetMacOsAppBundlePath();
            var stagingPath = AppOutputPath / "dmg-staging";
            if (Directory.Exists(stagingPath))
            {
                Directory.Delete(stagingPath, true);
            }
            if (File.Exists(MacOsDmgArtifactPath))
            {
                File.Delete(MacOsDmgArtifactPath);
            }

            Directory.CreateDirectory(stagingPath);
            try
            {
                ProcessTasks.StartProcess("/usr/bin/ditto",
                        $"\"{appBundle}\" \"{stagingPath / Path.GetFileName(appBundle.ToString())}\"")
                    .AssertZeroExitCode();
                File.CreateSymbolicLink(stagingPath / "Applications", "/Applications");
                ProcessTasks.StartProcess("/usr/bin/hdiutil",
                        $"create -volname \"ClassIsland\" -srcfolder \"{stagingPath}\" -ov -format UDZO \"{MacOsDmgArtifactPath}\"")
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

    AbsolutePath GetMacOsAppBundlePath()
    {
        var directPath = AppOutputPath / "ClassIsland.Desktop.app";
        if (Directory.Exists(directPath))
        {
            return directPath;
        }

        var binPath = RootDirectory / "ClassIsland.Desktop" / "bin" / Configuration.ToString();
        if (!Directory.Exists(binPath))
        {
            throw new InvalidOperationException($"找不到 macOS 应用包：{directPath}");
        }

        var appBundles = Directory.EnumerateDirectories(binPath, "ClassIsland.Desktop.app", SearchOption.AllDirectories)
            .Where(x =>
            {
                var segments = Path.GetRelativePath(binPath, x).Split(Path.DirectorySeparatorChar);
                return segments.Contains(RuntimeIdentifier) ||
                       !segments.Any(part => part.StartsWith("osx-", StringComparison.Ordinal));
            })
            .OrderByDescending(x => Path.GetRelativePath(binPath, x).Split(Path.DirectorySeparatorChar).Contains(RuntimeIdentifier))
            .ThenBy(x => x.Length)
            .ToList();
        if (appBundles.Count == 0)
        {
            throw new InvalidOperationException($"找不到 macOS 应用包，搜索目录：{binPath}");
        }
        if (appBundles.Count > 1)
        {
            Log.Warning("找到多个 macOS 应用包，使用：{Path}", appBundles[0]);
        }
        Log.Information("macOS 应用包路径：{Path}", appBundles[0]);
        return appBundles[0];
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
        .DependsOn(GenerateMacOsZip)
        .DependsOn(GenerateMacOsDmg)
        .DependsOn(PostCleanup);
    
    
}
