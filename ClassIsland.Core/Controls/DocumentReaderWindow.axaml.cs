using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using ClassIsland.Core.Extensions;
using ClassIsland.Core.Helpers;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Shared;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Core.Controls;

/// <summary>
/// DocumentReaderWindow.xaml 的交互逻辑
/// </summary>
/// <remarks>建议使用新的 <see cref="DocumentReaderView"/> 视图</remarks>
public partial class DocumentReaderWindow : MyWindow
{
    public static readonly StyledProperty<Uri> SourceProperty = AvaloniaProperty.Register<DocumentReaderWindow, Uri>(
        nameof(Source));

    public Uri Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public static readonly StyledProperty<bool> IsLoadingProperty = AvaloniaProperty.Register<DocumentReaderWindow, bool>(
        nameof(IsLoading));

    public bool IsLoading
    {
        get => GetValue(IsLoadingProperty);
        set => SetValue(IsLoadingProperty, value);
    }

    private string _markdown;

    public static readonly DirectProperty<DocumentReaderWindow, string> MarkdownProperty = AvaloniaProperty.RegisterDirect<DocumentReaderWindow, string>(
        nameof(Markdown), o => o.Markdown, (o, v) => o.Markdown = v);

    public string Markdown
    {
        get => _markdown;
        set => SetAndRaise(MarkdownProperty, ref _markdown, value);
    }

    /// <inheritdoc />
    public DocumentReaderWindow()
    {
        InitializeComponent();
        DataContext = this;
    }

    private async void LoadDocument()
    {
        try
        {
            IsLoading = true;
            if (Source.Scheme == "avares")
            {
                Markdown = await AssetLoader.ReadAllTextAsync(Source);
            }
            else if (Source.Scheme is "http" or "https")
            {
                using var client = new HttpClient();
                await using var stream = await client.GetStreamAsync(Source);
                using var reader = new StreamReader(stream);
                Markdown = await reader.ReadToEndAsync();
            }
            else
            {
                throw new InvalidOperationException("只支持从资源或 Http 源加载文档。");
            }

        }
        catch (Exception ex)
        {
            IAppHost.GetService<ILogger<DocumentReaderWindow>>().LogError(ex, "无法加载文档 {}", Source);
            this.ShowErrorToast($"无法加载文档 {Source}", ex);
        }
        IsLoading = false;
    }

    private void ButtonClose_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void DocumentReaderWindow_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
    }

    private void Control_OnLoaded(object? sender, RoutedEventArgs e)
    {
        LoadDocument();
    }
}
