using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Extensions;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Shared;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Core.Controls;

/// <summary>
/// Markdown 文档阅读器视图
/// </summary>
public partial class DocumentReaderView : ViewBase
{
    public static readonly StyledProperty<Uri> SourceProperty = AvaloniaProperty.Register<DocumentReaderView, Uri>(
        nameof(Source));

    public Uri Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public static readonly StyledProperty<bool> IsLoadingProperty = AvaloniaProperty.Register<DocumentReaderView, bool>(
        nameof(IsLoading));

    public bool IsLoading
    {
        get => GetValue(IsLoadingProperty);
        set => SetValue(IsLoadingProperty, value);
    }

    public static readonly DirectProperty<DocumentReaderView, string> MarkdownProperty = AvaloniaProperty.RegisterDirect<DocumentReaderView, string>(
        nameof(Markdown), o => o.Markdown, (o, v) => o.Markdown = v);

    public string Markdown
    {
        get;
        set => SetAndRaise(MarkdownProperty, ref field, value);
    } = "";

    /// <inheritdoc />
    public DocumentReaderView()
    {
        InitializeComponent();
        DataContext = this;
    }
    
    private async Task LoadDocument()
    {
        try
        {
            IsLoading = true;
            switch (Source.Scheme)
            {
                case "avares":
                    Markdown = await AssetLoader.ReadAllTextAsync(Source);
                    break;
                case "http" or "https":
                {
                    using var client = new HttpClient();
                    await using var stream = await client.GetStreamAsync(Source);
                    using var reader = new StreamReader(stream);
                    Markdown = await reader.ReadToEndAsync();
                    break;
                }
                default:
                    throw new InvalidOperationException("只支持从资源或 Http 源加载文档。");
            }
        }
        catch (Exception ex)
        {
            IAppHost.GetService<ILogger<DocumentReaderView>>().LogError(ex, "无法加载文档 {}", Source);
            this.ShowErrorToast($"无法加载文档 {Header as string ?? Source.ToString()}", ex);
        }
        IsLoading = false;
    }

    private void ButtonClose_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void DocumentReaderView_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
    }

    private void Control_OnLoaded(object? sender, RoutedEventArgs e)
    {
        _ = LoadDocument();
    }
}