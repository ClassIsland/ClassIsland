using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Extensions;
using ClassIsland.Core.Extensions.UI;
using FluentAvalonia.UI.Controls;

namespace ClassIsland.Views.WelcomePages;

public partial class LicensePage : UserControl
{
    public LicensePage()
    {
        InitializeComponent();
    }

    private async void ButtonShowOssLicense_OnClick(object? sender, RoutedEventArgs e)
    {
        var license = await AssetLoader.ReadAllTextAsync(new Uri("avares://ClassIsland/Assets/LICENSE.txt"));
        await new FAContentDialog()
        {
            Title = "开放源代码许可",
            Content = new TextBlock()
            {
                Text = license
            },
            PrimaryButtonText = "关闭",
            DefaultButton = FAContentDialogButton.Primary
        }.ShowAsyncAuto();
    }

    private void ButtonShowPrivacyLicense_OnClick(object? sender, RoutedEventArgs e)
    {
        _ = new DocumentReaderView()
        {
            Source = new Uri("avares://ClassIsland/Assets/Documents/Privacy_.md"),
            Header = "ClassIsland 隐私政策"
        }.ShowModal(this.FindAncestorOfType<ViewBase>());
    }
}
