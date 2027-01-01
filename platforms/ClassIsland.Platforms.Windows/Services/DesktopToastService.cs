using System.Buffers.Text;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Windows.UI.Notifications;
using Avalonia.Platform;
using Avalonia.Threading;
using ClassIsland.Core;
using ClassIsland.Platforms.Abstraction.Models;
using ClassIsland.Platforms.Abstraction.Services;
using ClassIsland.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Win32;
using SoundFlow.Enums;
using XmlDocument = Windows.Data.Xml.Dom.XmlDocument;

namespace ClassIsland.Platform.Windows.Services;

public class DesktopToastService : IDesktopToastService, IDisposable
{
    private static readonly HttpClient ImageHttpClient = new();

    private string AumId { get; }

    private Dictionary<string, Action> ActivationActions { get; } = new();

    private readonly object _temporaryFilesLock = new();
    private readonly HashSet<string> _temporaryFiles = [];
    
    public async Task ShowToastAsync(DesktopToastContent content)
    {
        var temporaryImagePaths = new List<string>();
        var toastBuilder = new ToastContentBuilder()
            .AddText(content.Title)
            .AddText(content.Body);
        var heroImageUri = await PrepareToastImageResourceAsync(content.HeroImageUri, temporaryImagePaths);
        var inlineImageUri = await PrepareToastImageResourceAsync(content.InlineImageUri, temporaryImagePaths);
        var logoImageUri = await PrepareToastImageResourceAsync(content.LogoImageUri, temporaryImagePaths);
        if (heroImageUri != null)
        {
            toastBuilder.AddHeroImage(heroImageUri);
        }
        if (inlineImageUri != null)
        {
            toastBuilder.AddInlineImage(inlineImageUri);
        }
        if (logoImageUri != null)
        {
            toastBuilder.AddAppLogoOverride(logoImageUri);
        }

        List<string> registeredActions = [];
        foreach (var (text, action) in content.Buttons)
        {
            var actionId = Guid.NewGuid().ToString();
            registeredActions.Add(actionId);
            ActivationActions[actionId] = action;
            toastBuilder.AddButton(text, ToastActivationType.Foreground, actionId);
        }

        var toastContent = toastBuilder
            .GetToastContent();
        toastContent.ActivationType = ToastActivationType.Foreground;
        var toastXml = new XmlDocument();
        toastXml.LoadXml(toastContent.GetContent());
        var toast = new ToastNotification(toastXml);
        toast.Activated += (sender, args) => Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (args is ToastActivatedEventArgs e && !string.IsNullOrWhiteSpace(e.Arguments)
                                                  && ActivationActions.TryGetValue(e.Arguments, out var action))
            {
                action();
                CleanUpActions();
                return;
            }
            content.Activated?.Invoke(sender, EventArgs.Empty);
            CleanUpActions();
        });
        if (Environment.OSVersion.Version >= WindowsVersions.Win10V1903)
        {
            toast.ExpiresOnReboot = true;
        }
        toast.Dismissed += (_, _) =>
        {
            CleanUpActions();
        };
        toast.Failed += (_, _) =>
        {
            CleanUpActions();
        };
        
        var notifier = ToastNotificationManagerCompat.CreateToastNotifier();
        notifier.Show(toast);

        return;
        
        void CleanUpActions()
        {
            foreach (var action in registeredActions)
            {
                ActivationActions.Remove(action);
            }
            foreach (var path in temporaryImagePaths)
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception)
                {
                    // 忽略清理临时文件时的异常，避免影响通知交互流程。
                }
                lock (_temporaryFilesLock)
                {
                    _temporaryFiles.Remove(path);
                }
            }
            temporaryImagePaths.Clear();
        }
    }

    public async Task ShowToastAsync(string title, string body, Action? activated = null)
    {
        await ShowToastAsync(new DesktopToastContent()
        {
            Title = title,
            Body = body,
            Activated = (sender, args) => activated?.Invoke()
        });
    }

    private async Task<Uri?> PrepareToastImageResourceAsync(Uri? sourceUri, List<string> temporaryImagePaths)
    {
        if (sourceUri == null)
        {
            return null;
        }

        string? imagePath = null;
        try
        {
            switch (sourceUri.Scheme)
            {
                case "file":
                    return sourceUri;
                case "avares":
                {
                    await using var stream = AssetLoader.Open(sourceUri);
                    imagePath = Path.GetTempFileName();
                    await using var fileStream = File.Create(imagePath);
                    await stream.CopyToAsync(fileStream);
                    break;
                }
                case "http" or "https":
                {
                    imagePath = Path.GetTempFileName();
                    await using var stream = await ImageHttpClient.GetStreamAsync(sourceUri);
                    await using var fileStream = File.Create(imagePath);
                    await stream.CopyToAsync(fileStream);
                    break;
                }
                default:
                    return null;
            }
        }
        catch (Exception)
        {
            if (imagePath != null)
            {
                try
                {
                    File.Delete(imagePath);
                }
                catch (Exception)
                {
                    // 忽略清理临时文件时的异常。
                }
            }
            return null;
        }
        if (imagePath == null)
        {
            return null;
        }
        lock (_temporaryFilesLock)
        {
            _temporaryFiles.Add(imagePath);
        }
        temporaryImagePaths.Add(imagePath);
        return new Uri(imagePath);
    }

    public void ActivateNotificationAction(Guid id)
    {
        
    }

    public void Dispose()
    {
        lock (_temporaryFilesLock)
        {
            foreach (var path in _temporaryFiles)
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception)
                {
                    // 忽略清理临时文件时的异常。
                }
            }
            _temporaryFiles.Clear();
        }
        ToastNotificationManagerCompat.Uninstall();
        GC.SuppressFinalize(this);
    }
}
