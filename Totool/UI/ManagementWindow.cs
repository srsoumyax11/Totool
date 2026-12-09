using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Totool.Core;
using Totool.Core.Abstractions;
using Totool.Core.Diagnostics;

namespace Totool.UI;

internal sealed class ManagementWindow : Window
{
    private const string GitHubHandle = "srsoumyax11";
    private const string ProfileUrl = "https://github.com/srsoumyax11";
    private const string GitHubUrl = "https://github.com/srsoumyax11/Totool";
    private const string BugReportUrl = "https://github.com/srsoumyax11/Totool/issues/new?template=bug_report.yml";
    private const string FeatureRequestUrl = "https://github.com/srsoumyax11/Totool/issues/new?template=feature_request.yml";
    private const string BuyLicenseUrl = "https://github.com/sponsors/srsoumyax11";
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/srsoumyax11/Totool/releases/latest";

    private static readonly HttpClient UpdateHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(8),
    };

    private readonly TotoolSettings _settings;
    private readonly List<(ITool Tool, CheckBox Box)> _toolBoxes = [];
    private readonly Dictionary<string, CheckBox> _categoryBoxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Key, Button NavButton, Border Indicator)> _navItems = [];
    private readonly ContentControl _pageHost;
    private readonly Dictionary<string, UIElement> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBlock _saveStatusText;
    private readonly Border _supporterBadge;
    private bool _isUpdatingChecks;

    public ManagementWindow()
    {
        _settings = TotoolSettings.Load();

        Title = "Totool";
        Width = 740;
        Height = 560;
        MinWidth = 640;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Totool.ico");
        BitmapFrame? bestIcon = LoadBestIconFrame(icoPath);
        if (bestIcon is not null)
        {
            Icon = bestIcon;
        }

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left Navigation Sidebar
        var sidebarBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(18, 128, 128, 128)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(28, 128, 128, 128)),
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(12, 16, 12, 16),
        };

        var sidebarStack = new Grid();
        sidebarStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sidebarStack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        sidebarStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Brand Header in Sidebar
        var brandPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(6, 0, 6, 18),
        };
        if (bestIcon is not null)
        {
            var logo = new Image
            {
                Source = bestIcon,
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
            brandPanel.Children.Add(logo);
        }

        var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        brandText.Children.Add(new TextBlock
        {
            Text = "Totool",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
        });
        brandText.Children.Add(new TextBlock
        {
            Text = "Right-Click Utilities",
            FontSize = 11,
            Opacity = 0.65,
        });
        brandPanel.Children.Add(brandText);
        Grid.SetRow(brandPanel, 0);
        sidebarStack.Children.Add(brandPanel);

        // Nav Buttons
        var navStack = new StackPanel();
        navStack.Children.Add(CreateNavButton("tools", "Context Menu Tools"));
        var errCount = ErrorLogStore.GetCount();
        navStack.Children.Add(CreateNavButton("errors", errCount > 0 ? $"Errors & Logs ({errCount})" : "Errors & Logs"));
        navStack.Children.Add(CreateNavButton("notes", "Notes & Compatibility"));
        navStack.Children.Add(CreateNavButton("about", "About & Support"));
        Grid.SetRow(navStack, 1);
        sidebarStack.Children.Add(navStack);

        // Sidebar Footer: Supporter Badge + GitHub handle
        var sidebarFooter = new StackPanel();
        _supporterBadge = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(26, 22, 163, 74)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, 22, 163, 74)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 6),
            Visibility = _settings.IsSupporter ? Visibility.Visible : Visibility.Collapsed,
            Child = new TextBlock
            {
                Text = "Supporter Edition ✓",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(34, 197, 94)),
            },
        };
        sidebarFooter.Children.Add(_supporterBadge);

        var githubHandleBtn = new Button
        {
            Content = $"GitHub: @{GitHubHandle}",
            FontSize = 11.5,
            Opacity = 0.78,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(8, 5, 8, 5),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = ProfileUrl,
        };
        githubHandleBtn.Click += (_, _) => OpenUrl(ProfileUrl);
        sidebarFooter.Children.Add(githubHandleBtn);

        Grid.SetRow(sidebarFooter, 2);
        sidebarStack.Children.Add(sidebarFooter);

        sidebarBorder.Child = sidebarStack;
        Grid.SetColumn(sidebarBorder, 0);
        root.Children.Add(sidebarBorder);

        // Right Content Area
        var contentGrid = new Grid { Margin = new Thickness(22, 18, 22, 16) };
        contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _pages["tools"] = BuildToolsPage();
        _pages["errors"] = BuildErrorsPage();
        _pages["notes"] = BuildNotesPage();
        _pages["about"] = BuildAboutPage();

        _pageHost = new ContentControl();
        Grid.SetRow(_pageHost, 0);
        contentGrid.Children.Add(_pageHost);

        // Footer
        var footer = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        _saveStatusText = new TextBlock
        {
            Text = "Changes apply immediately on your next right-click.",
            Opacity = 0.65,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(_saveStatusText, Dock.Left);
        footer.Children.Add(_saveStatusText);

        var closeBtn = new Button
        {
            Content = "Done",
            Padding = new Thickness(20, 6, 20, 6),
            HorizontalAlignment = HorizontalAlignment.Right,
            IsDefault = true,
        };
        closeBtn.Click += (_, _) => Close();
        footer.Children.Add(closeBtn);

        Grid.SetRow(footer, 1);
        contentGrid.Children.Add(footer);

        Grid.SetColumn(contentGrid, 1);
        root.Children.Add(contentGrid);

        Content = root;
        SelectPage("tools");
    }

    private Button CreateNavButton(string key, string label)
    {
        var indicator = new Border
        {
            Width = 3,
            Height = 16,
            CornerRadius = new CornerRadius(2),
            Background = new SolidColorBrush(Color.FromRgb(22, 163, 74)),
            Margin = new Thickness(0, 0, 10, 0),
            Visibility = Visibility.Hidden,
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(indicator);
        row.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var btn = new Button
        {
            Content = row,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 4),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
        };
        btn.Click += (_, _) => SelectPage(key);

        _navItems.Add((key, btn, indicator));
        return btn;
    }

    private void SelectPage(string key)
    {
        if (_pages.TryGetValue(key, out var page))
        {
            _pageHost.Content = page;
        }

        foreach (var (itemKey, btn, indicator) in _navItems)
        {
            var active = string.Equals(itemKey, key, StringComparison.OrdinalIgnoreCase);
            indicator.Visibility = active ? Visibility.Visible : Visibility.Hidden;
            btn.Background = active
                ? new SolidColorBrush(Color.FromArgb(24, 128, 128, 128))
                : Brushes.Transparent;
            btn.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private Grid BuildToolsPage()
    {
        var outer = new Grid();
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock
        {
            Text = "Context Menu Tools",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = "Choose which tools appear when you right-click files in Explorer.",
            FontSize = 12,
            Opacity = 0.68,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0),
        });
        Grid.SetColumn(titleStack, 0);
        header.Children.Add(titleStack);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0),
        };
        var enableAllBtn = new Button
        {
            Content = "Enable All",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 0),
        };
        enableAllBtn.Click += (_, _) => SetAllToolsEnabled(true);

        var disableAllBtn = new Button
        {
            Content = "Hide All",
            Padding = new Thickness(10, 5, 10, 5),
        };
        disableAllBtn.Click += (_, _) => SetAllToolsEnabled(false);

        actions.Children.Add(enableAllBtn);
        actions.Children.Add(disableAllBtn);
        Grid.SetColumn(actions, 1);
        header.Children.Add(actions);

        Grid.SetRow(header, 0);
        outer.Children.Add(header);

        var listStack = new StackPanel();
        var grouped = ToolRegistry.Default.AllTools.GroupBy(t => t.Category, StringComparer.OrdinalIgnoreCase);

        foreach (var group in grouped)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(30, 128, 128, 128)),
                Background = new SolidColorBrush(Color.FromArgb(12, 128, 128, 128)),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 10),
            };

            var cardStack = new StackPanel();
            var toolsInGroup = group.ToList();

            var catCheck = new CheckBox
            {
                Content = $"{group.Key} ({toolsInGroup.Count})",
                FontWeight = FontWeights.SemiBold,
                FontSize = 13.5,
                Margin = new Thickness(0, 0, 0, 6),
            };
            var categoryKey = group.Key;
            catCheck.Checked += (_, _) => OnCategoryToggled(categoryKey, true);
            catCheck.Unchecked += (_, _) => OnCategoryToggled(categoryKey, false);
            _categoryBoxes[categoryKey] = catCheck;
            cardStack.Children.Add(catCheck);

            foreach (var tool in toolsInGroup)
            {
                var toolRow = new CheckBox
                {
                    IsChecked = _settings.IsToolEnabled(tool.Id),
                    Margin = new Thickness(22, 4, 0, 4),
                };

                var labelStack = new StackPanel();
                labelStack.Children.Add(new TextBlock
                {
                    Text = tool.Name,
                    FontWeight = FontWeights.Medium,
                });
                labelStack.Children.Add(new TextBlock
                {
                    Text = tool.Description,
                    FontSize = 11.5,
                    Opacity = 0.65,
                    TextWrapping = TextWrapping.Wrap,
                });
                toolRow.Content = labelStack;

                var capturedTool = tool;
                toolRow.Checked += (_, _) => OnToolToggled(capturedTool, true);
                toolRow.Unchecked += (_, _) => OnToolToggled(capturedTool, false);

                _toolBoxes.Add((tool, toolRow));
                cardStack.Children.Add(toolRow);
            }

            card.Child = cardStack;
            listStack.Children.Add(card);
        }

        RefreshCategoryCheckboxes();

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 4, 0),
            Content = listStack,
        };
        Grid.SetRow(scroll, 1);
        outer.Children.Add(scroll);

        return outer;
    }

    private Grid BuildErrorsPage()
    {
        var outer = new Grid();
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock
        {
            Text = "Errors & Logs",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = "Local SQLite diagnostics log. Export and attach when reporting a bug.",
            FontSize = 12,
            Opacity = 0.68,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0),
        });
        Grid.SetColumn(titleStack, 0);
        header.Children.Add(titleStack);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };

        var listStack = new StackPanel();

        var refreshBtn = new Button
        {
            Content = "Refresh",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 0),
        };
        refreshBtn.Click += (_, _) => PopulateErrorLogs(listStack);

        var exportBtn = new Button
        {
            Content = "Export...",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 0),
        };
        exportBtn.Click += (_, _) => ExportErrorLogs();

        var clearBtn = new Button
        {
            Content = "Clear",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 0),
        };
        clearBtn.Click += (_, _) =>
        {
            ErrorLogStore.Clear();
            PopulateErrorLogs(listStack);
            _saveStatusText.Text = "Diagnostics logs cleared.";
        };

        var reportBtn = new Button
        {
            Content = "Report Bug",
            Padding = new Thickness(10, 5, 10, 5),
        };
        reportBtn.Click += (_, _) => OpenUrl(BugReportUrl);

        actions.Children.Add(refreshBtn);
        actions.Children.Add(exportBtn);
        actions.Children.Add(clearBtn);
        actions.Children.Add(reportBtn);
        Grid.SetColumn(actions, 1);
        header.Children.Add(actions);

        Grid.SetRow(header, 0);
        outer.Children.Add(header);

        PopulateErrorLogs(listStack);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 4, 0),
            Content = listStack,
        };
        Grid.SetRow(scroll, 1);
        outer.Children.Add(scroll);

        return outer;
    }

    private static void PopulateErrorLogs(StackPanel listStack)
    {
        listStack.Children.Clear();
        var entries = ErrorLogStore.GetRecent(100);
        if (entries.Count == 0)
        {
            listStack.Children.Add(CreateInfoCard(
                "No Errors Recorded ✓",
                $"Everything is running smoothly.\nDiagnostics database: {ErrorLogStore.DefaultDbPath}"));
            return;
        }

        foreach (var entry in entries)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(65, 205, 92, 92)),
                Background = new SolidColorBrush(Color.FromArgb(14, 205, 92, 92)),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8),
            };

            var stack = new StackPanel();
            var meta = $"{entry.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}  •  {entry.Source}";
            if (!string.IsNullOrWhiteSpace(entry.ToolId))
            {
                meta += $"  •  {entry.ToolId}";
            }
            if (!string.IsNullOrWhiteSpace(entry.FileExtension))
            {
                meta += $" ({entry.FileExtension})";
            }

            stack.Children.Add(new TextBlock
            {
                Text = meta,
                FontSize = 11.5,
                Opacity = 0.72,
            });

            stack.Children.Add(new TextBlock
            {
                Text = entry.Message,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.IndianRed,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
            });

            if (!string.IsNullOrWhiteSpace(entry.Details))
            {
                stack.Children.Add(new TextBox
                {
                    Text = entry.Details,
                    IsReadOnly = true,
                    MaxHeight = 90,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    BorderThickness = new Thickness(0),
                    Background = new SolidColorBrush(Color.FromArgb(18, 128, 128, 128)),
                    Padding = new Thickness(6),
                    Margin = new Thickness(0, 6, 0, 0),
                });
            }

            card.Child = stack;
            listStack.Children.Add(card);
        }
    }

    private void ExportErrorLogs()
    {
        var entries = ErrorLogStore.GetRecent(500);
        if (entries.Count == 0)
        {
            _saveStatusText.Text = "No error logs to export.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            FileName = $"totool-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
            DefaultExt = ".txt",
            Filter = "Text Report (*.txt)|*.txt|JSON Report (*.json)|*.json",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var content = dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? ErrorLogStore.ExportAsJson(entries)
            : ErrorLogStore.ExportAsText(entries);

        File.WriteAllText(dialog.FileName, content);
        _saveStatusText.Text = $"Exported {entries.Count} log(s) to {Path.GetFileName(dialog.FileName)}.";
    }

    private ScrollViewer BuildNotesPage()
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = "Notes & Compatibility",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 12),
        });

        stack.Children.Add(CreateInfoCard(
            "How to Use Totool",
            "• Right-click any supported file in Windows 10 or Windows 11 File Explorer and open the Totool submenu.\n" +
            "• Multi-select images or PDFs to batch-process them or combine them into a single PDF."));

        stack.Children.Add(CreateInfoCard(
            "Compatibility & Limits",
            "• Windows 11 (22H2 / 24H2, x64): Full native modern context menu support.\n" +
            "• Windows 10 (19041+): Accessible via the classic context menu.\n" +
            "• Privacy: 100% offline processing — no files, hashes, or telemetry ever leave your PC.\n" +
            "• PDF Encryption Note: Standard and 128-bit encrypted PDFs are supported; AES-256 encrypted PDFs cannot be unlocked.\n" +
            "• Formats: Everyday & web (PNG, JPG, JFIF, WebP, AVIF, JXL, APNG, QOI, HEIC/HEIF, ICO, SVG, BMP, TIFF, GIF), Pro/Dev/VFX (TGA, DDS, EXR, HDR, JP2, PSD/PSB, Camera RAWs, Netpbm, PCX, FITS, SGI, XBM/XPM), plus PDF, ZIP, JSON, Offline OCR, and Checksum/Hash on all files."));

        var troubleCard = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(30, 128, 128, 128)),
            Background = new SolidColorBrush(Color.FromArgb(12, 128, 128, 128)),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 10),
        };
        var troubleStack = new StackPanel();
        troubleStack.Children.Add(new TextBlock
        {
            Text = "Troubleshooting",
            FontWeight = FontWeights.SemiBold,
            FontSize = 13.5,
            Margin = new Thickness(0, 0, 0, 4),
        });
        troubleStack.Children.Add(new TextBlock
        {
            Text = "If the Totool icon or menu entry looks stale after an update, restarting Windows File Explorer refreshes the shell cache.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.78,
            Margin = new Thickness(0, 0, 0, 10),
        });

        var restartBtn = new Button
        {
            Content = "Restart File Explorer",
            Padding = new Thickness(12, 6, 12, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        restartBtn.Click += (_, _) => RestartExplorer();
        troubleStack.Children.Add(restartBtn);
        troubleCard.Child = troubleStack;
        stack.Children.Add(troubleCard);

        return new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 4, 0),
            Content = stack,
        };
    }

    private ScrollViewer BuildAboutPage()
    {
        var stack = new StackPanel();

        stack.Children.Add(new TextBlock
        {
            Text = "About & Support",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 12),
        });

        // Clean Support / Buy Card
        var supportCard = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(65, 22, 163, 74)),
            Background = new SolidColorBrush(Color.FromArgb(14, 22, 163, 74)),
            Padding = new Thickness(16, 14, 16, 14),
            Margin = new Thickness(0, 0, 0, 12),
        };
        var supportStack = new StackPanel();
        supportStack.Children.Add(new TextBlock
        {
            Text = "Support Totool",
            FontWeight = FontWeights.SemiBold,
            FontSize = 14.5,
            Margin = new Thickness(0, 0, 0, 4),
        });
        supportStack.Children.Add(new TextBlock
        {
            Text = "Totool is free to use forever — no ads, no nag popups, and no locked features. " +
                   "If Totool saves you time, consider buying a Supporter License to back future updates.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.85,
            LineHeight = 19,
            Margin = new Thickness(0, 0, 0, 12),
        });

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        var buyBtn = new Button
        {
            Content = "Buy Supporter License",
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(0, 0, 8, 0),
            Background = new SolidColorBrush(Color.FromRgb(16, 124, 65)),
            Foreground = Brushes.White,
        };
        buyBtn.Click += (_, _) => OpenUrl(BuyLicenseUrl);

        var githubBtn = new Button
        {
            Content = "View on GitHub",
            Padding = new Thickness(14, 6, 14, 6),
        };
        githubBtn.Click += (_, _) => OpenUrl(GitHubUrl);

        btnRow.Children.Add(buyBtn);
        btnRow.Children.Add(githubBtn);
        supportStack.Children.Add(btnRow);

        // Optional Supporter Key
        var keyGrid = new Grid();
        keyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        keyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var keyBox = new TextBox
        {
            Text = _settings.SupporterKey ?? string.Empty,
            Padding = new Thickness(8, 5, 8, 5),
            ToolTip = "Optional supporter key",
        };
        var activateBtn = new Button
        {
            Content = _settings.IsSupporter ? "Update Key" : "Activate",
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 5, 12, 5),
        };
        activateBtn.Click += (_, _) =>
        {
            _settings.SupporterKey = string.IsNullOrWhiteSpace(keyBox.Text) ? null : keyBox.Text.Trim();
            _settings.Save();
            _supporterBadge.Visibility = _settings.IsSupporter ? Visibility.Visible : Visibility.Collapsed;
            activateBtn.Content = _settings.IsSupporter ? "Update Key" : "Activate";
            _saveStatusText.Text = _settings.IsSupporter
                ? "Thank you for supporting Totool!"
                : "Supporter key cleared.";
        };

        Grid.SetColumn(keyBox, 0);
        Grid.SetColumn(activateBtn, 1);
        keyGrid.Children.Add(keyBox);
        keyGrid.Children.Add(activateBtn);

        supportStack.Children.Add(new TextBlock
        {
            Text = "Supporter Key (optional)",
            FontSize = 12,
            Opacity = 0.72,
            Margin = new Thickness(0, 0, 0, 4),
        });
        supportStack.Children.Add(keyGrid);
        supportCard.Child = supportStack;
        stack.Children.Add(supportCard);

        // Feedback, Feature Requests & Bug Reports
        var feedbackCard = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(30, 128, 128, 128)),
            Background = new SolidColorBrush(Color.FromArgb(12, 128, 128, 128)),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 12),
        };
        var feedbackStack = new StackPanel();
        feedbackStack.Children.Add(new TextBlock
        {
            Text = "Feedback, Ideas & Bug Reports",
            FontWeight = FontWeights.SemiBold,
            FontSize = 13.5,
            Margin = new Thickness(0, 0, 0, 4),
        });
        feedbackStack.Children.Add(new TextBlock
        {
            Text = "Have a new tool idea, feature suggestion, or spotted a bug? Open a pre-filled issue directly on GitHub.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            Margin = new Thickness(0, 0, 0, 10),
        });

        var feedbackBtns = new StackPanel { Orientation = Orientation.Horizontal };
        var suggestBtn = new Button
        {
            Content = "Suggest Feature / Tool",
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 8, 0),
        };
        suggestBtn.Click += (_, _) => OpenUrl(FeatureRequestUrl);

        var bugBtn = new Button
        {
            Content = "Report a Bug",
            Padding = new Thickness(12, 6, 12, 6),
        };
        bugBtn.Click += (_, _) => OpenUrl(BugReportUrl);

        feedbackBtns.Children.Add(suggestBtn);
        feedbackBtns.Children.Add(bugBtn);
        feedbackStack.Children.Add(feedbackBtns);
        feedbackCard.Child = feedbackStack;
        stack.Children.Add(feedbackCard);

        var version = GetCurrentAppVersion();
        var appInfoCard = CreateInfoCard(
            "App Info",
            $"Version: {version}\n" +
            $"Settings File: {TotoolSettings.SettingsPath}\n" +
            "Built with .NET 10, WPF Fluent, PDFsharp, and Windows Imaging.");

        if (appInfoCard.Child is StackPanel appInfoStack)
        {
            var updateRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 10, 0, 0),
            };
            var checkUpdateBtn = new Button
            {
                Content = "Check for Updates",
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(0, 0, 10, 0),
            };
            var downloadUpdateBtn = new Button
            {
                Content = "Download Update",
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(0, 0, 10, 0),
                Background = new SolidColorBrush(Color.FromRgb(16, 124, 65)),
                Foreground = Brushes.White,
                Visibility = Visibility.Collapsed,
            };
            var updateStatus = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12,
                Opacity = 0.85,
            };

            string? latestReleaseUrl = null;
            downloadUpdateBtn.Click += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(latestReleaseUrl))
                {
                    OpenUrl(latestReleaseUrl);
                }
            };
            checkUpdateBtn.Click += async (_, _) =>
            {
                checkUpdateBtn.IsEnabled = false;
                checkUpdateBtn.Content = "Checking...";
                downloadUpdateBtn.Visibility = Visibility.Collapsed;
                updateStatus.Text = string.Empty;

                var (statusText, releaseUrl) = await CheckForUpdatesAsync(version);
                updateStatus.Text = statusText;
                latestReleaseUrl = releaseUrl;
                downloadUpdateBtn.Visibility = string.IsNullOrWhiteSpace(releaseUrl)
                    ? Visibility.Collapsed
                    : Visibility.Visible;

                checkUpdateBtn.Content = "Check for Updates";
                checkUpdateBtn.IsEnabled = true;
            };

            updateRow.Children.Add(checkUpdateBtn);
            updateRow.Children.Add(downloadUpdateBtn);
            updateRow.Children.Add(updateStatus);
            appInfoStack.Children.Add(updateRow);
        }

        stack.Children.Add(appInfoCard);

        return new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 4, 0),
            Content = stack,
        };
    }

    private static Border CreateInfoCard(string title, string body)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13.5,
            Margin = new Thickness(0, 0, 0, 6),
        });
        stack.Children.Add(new TextBlock
        {
            Text = body,
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.82,
            LineHeight = 20,
        });

        return new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(30, 128, 128, 128)),
            Background = new SolidColorBrush(Color.FromArgb(12, 128, 128, 128)),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 10),
            Child = stack,
        };
    }

    private static BitmapFrame? LoadBestIconFrame(string icoPath)
    {
        if (!File.Exists(icoPath))
        {
            return null;
        }

        try
        {
            var decoder = new IconBitmapDecoder(
                new Uri(icoPath, UriKind.Absolute),
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            return decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
        }
        catch
        {
            return BitmapFrame.Create(new Uri(icoPath, UriKind.Absolute));
        }
    }

    private void OnToolToggled(ITool tool, bool enabled)
    {
        if (_isUpdatingChecks)
        {
            return;
        }

        _settings.SetToolEnabled(tool.Id, enabled);
        _settings.Save();
        RefreshCategoryCheckboxes();
        _saveStatusText.Text = $"Saved — \"{tool.Name}\" {(enabled ? "enabled" : "hidden")}.";
    }

    private void OnCategoryToggled(string category, bool enabled)
    {
        if (_isUpdatingChecks)
        {
            return;
        }

        _isUpdatingChecks = true;
        foreach (var (tool, box) in _toolBoxes.Where(x => string.Equals(x.Tool.Category, category, StringComparison.OrdinalIgnoreCase)))
        {
            box.IsChecked = enabled;
            _settings.SetToolEnabled(tool.Id, enabled);
        }
        _isUpdatingChecks = false;

        _settings.Save();
        _saveStatusText.Text = $"Saved — all {category} tools {(enabled ? "enabled" : "hidden")}.";
    }

    private void SetAllToolsEnabled(bool enabled)
    {
        _isUpdatingChecks = true;
        foreach (var (tool, box) in _toolBoxes)
        {
            box.IsChecked = enabled;
            _settings.SetToolEnabled(tool.Id, enabled);
        }
        _isUpdatingChecks = false;

        RefreshCategoryCheckboxes();
        _settings.Save();
        _saveStatusText.Text = enabled ? "All tools enabled." : "All tools hidden from context menu.";
    }

    private void RefreshCategoryCheckboxes()
    {
        _isUpdatingChecks = true;
        foreach (var (category, catBox) in _categoryBoxes)
        {
            var items = _toolBoxes
                .Where(x => string.Equals(x.Tool.Category, category, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var enabledCount = items.Count(x => x.Box.IsChecked == true);
            catBox.IsChecked = enabledCount == items.Count
                ? true
                : enabledCount == 0
                    ? false
                    : null;
        }
        _isUpdatingChecks = false;
    }

    private static string GetCurrentAppVersion()
    {
        try
        {
            var pkgVer = Windows.ApplicationModel.Package.Current.Id.Version;
            return $"{pkgVer.Major}.{pkgVer.Minor}.{pkgVer.Build}";
        }
        catch
        {
            return Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.1.10";
        }
    }

    private static async Task<(string StatusText, string? ReleaseUrl)> CheckForUpdatesAsync(string currentVersion)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            req.Headers.UserAgent.ParseAdd("Totool");
            using var resp = await UpdateHttpClient.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                return ("Could not check for updates right now.", null);
            }

            await using var stream = await resp.Content.ReadAsStreamAsync();
            using var doc = await JsonDocument.ParseAsync(stream);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag))
            {
                return ("No releases found yet.", null);
            }

            var cleanTag = tag.TrimStart('v', 'V');
            if (Version.TryParse(cleanTag, out var latestVer)
                && Version.TryParse(currentVersion, out var currentVer)
                && latestVer > currentVer)
            {
                return ($"Update available: v{cleanTag}", htmlUrl);
            }

            return ($"You're on the latest version (v{currentVersion}) ✓", null);
        }
        catch
        {
            return ("Could not check for updates (offline or network error).", null);
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch errors.
        }
    }

    private void RestartExplorer()
    {
        var confirm = MessageBox.Show(
            this,
            "This will briefly close and reopen Windows File Explorer windows. Continue?",
            "Restart File Explorer",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            foreach (var proc in Process.GetProcessesByName("explorer"))
            {
                proc.Kill();
            }
            System.Threading.Thread.Sleep(600);
            if (Process.GetProcessesByName("explorer").Length == 0)
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
            }
            _saveStatusText.Text = "File Explorer restarted.";
        }
        catch (Exception ex)
        {
            _saveStatusText.Text = $"Could not restart Explorer: {ex.Message}";
        }
    }
}
