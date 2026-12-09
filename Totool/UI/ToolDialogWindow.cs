using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Totool.Core;
using Totool.Core.Abstractions;
using Path = System.IO.Path;

namespace Totool.UI;

/// <summary>
/// Compact, Fluent-themed settings-and-save dialog dynamically generated from an <see cref="ITool"/>'s
/// <see cref="ToolOptionDescriptor"/> metadata.
/// </summary>
internal sealed class ToolDialogWindow : Window, IDisposable
{
    private readonly ITool _tool;
    private readonly List<string> _inputPaths;
    private readonly string _inputPath;
    private readonly bool _isBatchFolderMode;
    private readonly bool _isFolderOutputMode;
    private readonly bool _isBatchCombinedFileMode;
    private readonly StackPanel? _checksumListPanel;
    private readonly TextBox? _checksumVerifyBox;
    private readonly TextBlock? _checksumVerifyResult;
    private List<ChecksumEntry> _computedChecksums = [];
    private readonly StackPanel? _reorderListPanel;
    private readonly Dictionary<string, BitmapSource?> _thumbnailCache = new(StringComparer.OrdinalIgnoreCase);
    private Point _dragStartPoint;
    private int _draggingIndex = -1;
    private bool _isDraggingRow;
    private readonly Dictionary<string, Func<object?>> _optionReaders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ComboBox> _dropdownControls = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBox> _textControls = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CheckBox> _toggleControls = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<(ToolOptionDescriptor Option, Slider Slider)>> _linkedSliders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(ToolOptionDescriptor Option, FrameworkElement Element)> _optionControls = [];
    private readonly List<(string Key, CheckBox Check)> _metadataChecks = [];
    private readonly StackPanel? _metadataListPanel;
    private readonly TextBlock? _metadataStatusText;
    private TextBlock? _rightEstimateText;
    private readonly TextBox _outputPathBox;
    private readonly CheckBox _overwriteBox;
    private readonly ProgressBar _progressBar;
    private readonly TextBlock _statusText;
    private readonly Border _successBanner;
    private readonly System.Windows.Shapes.Path _checkmarkPath;
    private readonly TextBlock _successText;
    private readonly Button _saveButton;
    private readonly Button _cancelButton;
    private readonly Button _openFolderButton;
    private readonly Button _copyFileButton;
    private readonly TotoolSettings _settings;
    private readonly Border? _previewCard;
    private readonly Border? _previewSkeleton;
    private readonly Image? _previewImage;
    private bool _isSyncingPreset;
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _previewCts;
    private string? _lastSavedPath;

    public ToolDialogWindow(ITool tool, IReadOnlyList<string> inputPaths)
    {
        _tool = tool;
        _settings = TotoolSettings.Load();
        _inputPaths = inputPaths.ToList();
        _inputPath = _inputPaths[0];
        _isBatchFolderMode = inputPaths.Count > 1 && tool is IBatchTool { CombinesToSingleFile: false };
        _isFolderOutputMode = _isBatchFolderMode || tool.OutputsToFolder;
        _isBatchCombinedFileMode = inputPaths.Count > 1 && tool is IBatchTool { CombinesToSingleFile: true };

        Title = $"Totool — {tool.Category} › {tool.Name}";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height * 0.9);
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        MinHeight = 260;

        var icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Totool.ico");
        if (File.Exists(icoPath))
        {
            Icon = BitmapFrame.Create(new Uri(icoPath, UriKind.Absolute));
        }

        var root = new StackPanel
        {
            Margin = new Thickness(20),
        };

        // Simple plain file name + size at top (no box)
        var totalBytes = inputPaths.Sum(p => File.Exists(p) ? new FileInfo(p).Length : 0L);
        var inputSummaryText = inputPaths.Count > 1
            ? $"{inputPaths.Count} files selected  •  {FormatBytes(totalBytes)} total"
            : $"{Path.GetFileName(_inputPath)}  •  {FormatBytes(totalBytes)}";

        root.Children.Add(new TextBlock
        {
            Text = inputSummaryText,
            Opacity = 0.8,
            Margin = new Thickness(0, 0, 0, 12),
            TextWrapping = TextWrapping.Wrap,
        });

        // Dynamic tool options (supporting GroupKey side-by-side rows and VisibleWhen)
        for (var i = 0; i < tool.Options.Count; i++)
        {
            var option = tool.Options[i];
            if (!string.IsNullOrEmpty(option.GroupKey)
                && i + 1 < tool.Options.Count
                && string.Equals(tool.Options[i + 1].GroupKey, option.GroupKey, StringComparison.Ordinal))
            {
                var next = tool.Options[i + 1];
                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var left = BuildOptionControl(option);
                var right = BuildOptionControl(next);
                Grid.SetColumn(left, 0);
                Grid.SetColumn(right, 2);
                rowGrid.Children.Add(left);
                rowGrid.Children.Add(right);

                _optionControls.Add((option, left));
                _optionControls.Add((next, right));
                root.Children.Add(rowGrid);
                i++;
            }
            else
            {
                var ctrl = BuildOptionControl(option);
                _optionControls.Add((option, ctrl));
                root.Children.Add(ctrl);
            }
        }
        RefreshOptionVisibility();
        AttachImageResizeAspectSync();

        // Draggable file order list with thumbnails for combined outputs (Merge PDFs, Multi-Image -> PDF)
        if (_isBatchCombinedFileMode)
        {
            root.Children.Add(new TextBlock
            {
                Text = "Order (drag to arrange)",
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, 0, 0, 6),
            });

            _reorderListPanel = new StackPanel();
            var listBorder = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
                Background = new SolidColorBrush(Color.FromArgb(14, 128, 128, 128)),
                Padding = new Thickness(6),
                Margin = new Thickness(0, 0, 0, 10),
                MaxHeight = 200,
                Child = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = _reorderListPanel,
                },
            };
            root.Children.Add(listBorder);
            RebuildReorderList();
        }

        // Interactive metadata checklist (checked = remove with strikethrough, unchecked = keep)
        if (tool is IMetadataInspector metadataInspector)
        {
            var metaLabel = new TextBlock
            {
                Text = "Metadata Found (checked items will be removed)",
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, 0, 0, 6),
            };
            root.Children.Add(metaLabel);

            _metadataStatusText = new TextBlock
            {
                Text = "Scanning metadata...",
                Opacity = 0.7,
                FontSize = 12,
                Margin = new Thickness(2, 2, 2, 2),
            };

            _metadataListPanel = new StackPanel();
            _metadataListPanel.Children.Add(_metadataStatusText);

            var metaBorder = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
                Background = new SolidColorBrush(Color.FromArgb(14, 128, 128, 128)),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 10),
                MaxHeight = 155,
                Child = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = _metadataListPanel,
                },
            };
            root.Children.Add(metaBorder);

            Loaded += (_, _) => Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                () => LoadMetadataChecklistAsync(metadataInspector));
        }

        // Interactive checksum readout + verify box
        if (tool is IChecksumInspector checksumInspector)
        {
            var hashLabel = new TextBlock
            {
                Text = "Computed Checksums",
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, 0, 0, 6),
            };
            root.Children.Add(hashLabel);

            _checksumListPanel = new StackPanel();
            _checksumListPanel.Children.Add(new TextBlock
            {
                Text = "Computing hashes...",
                Opacity = 0.7,
                FontSize = 12,
                Margin = new Thickness(2),
            });

            var hashBorder = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
                Background = new SolidColorBrush(Color.FromArgb(14, 128, 128, 128)),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Child = _checksumListPanel,
            };
            root.Children.Add(hashBorder);

            _checksumVerifyBox = new TextBox
            {
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 0, 0, 4),
                ToolTip = "Paste an expected hash here to verify against the computed checksums",
            };
            _checksumVerifyBox.TextChanged += (_, _) => UpdateChecksumVerification();
            root.Children.Add(new TextBlock
            {
                Text = "Verify against expected hash (optional)",
                FontWeight = FontWeights.Medium,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4),
            });
            root.Children.Add(_checksumVerifyBox);

            _checksumVerifyResult = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 8),
            };
            root.Children.Add(_checksumVerifyResult);

            Loaded += (_, _) => Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                () => LoadChecksumsAsync(checksumInspector));
        }

        // Fixed-height image preview card with skeleton placeholder (prevents layout shift)
        if (tool is IToolPreview previewCap)
        {
            if (previewCap.HasVisualPreview)
            {
                var previewHost = new Grid();
                _previewSkeleton = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.FromArgb(24, 128, 128, 128)),
                    Width = 220,
                    Height = 132,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = "Loading preview...",
                        Opacity = 0.45,
                        FontSize = 11.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                };
                _previewImage = new Image
                {
                    MaxHeight = 140,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed,
                };
                previewHost.Children.Add(_previewSkeleton);
                previewHost.Children.Add(_previewImage);

                if (_rightEstimateText is null)
                {
                    _rightEstimateText = new TextBlock
                    {
                        Text = "Calculating...",
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128)),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 6),
                    };
                    root.Children.Add(_rightEstimateText);
                }

                _previewCard = new Border
                {
                    Height = 158,
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
                    Background = new SolidColorBrush(Color.FromArgb(14, 128, 128, 128)),
                    Padding = new Thickness(8),
                    Margin = new Thickness(0, 4, 0, 8),
                    Child = previewHost,
                };
                root.Children.Add(_previewCard);
            }

            Loaded += (_, _) => Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                () => SchedulePreviewRefresh(immediate: true));
        }

        // Save Path section
        var saveLabel = new TextBlock
        {
            Text = _isFolderOutputMode ? "Save to Folder" : "Save As",
            FontWeight = FontWeights.Medium,
            Margin = new Thickness(0, 8, 0, 4),
        };
        root.Children.Add(saveLabel);

        var pathGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _outputPathBox = new TextBox
        {
            Text = GetDefaultOutput(),
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(8, 5, 8, 5),
        };
        _outputPathBox.TextChanged += (_, _) => UpdateOutputSummaryNameOnly();
        UpdateOutputSummaryNameOnly();
        Grid.SetColumn(_outputPathBox, 0);

        var browseButton = new Button
        {
            Content = "Browse...",
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 5, 12, 5),
        };
        browseButton.Click += OnBrowseClicked;
        Grid.SetColumn(browseButton, 1);

        pathGrid.Children.Add(_outputPathBox);
        pathGrid.Children.Add(browseButton);
        root.Children.Add(pathGrid);

        var canOverwrite = !_isBatchCombinedFileMode
            && tool.SupportsOverwrite
            && !inputPaths.Any(p => ToolRegistry.IsDecodeOnlyImageExtension(Path.GetExtension(p)));

        _overwriteBox = new CheckBox
        {
            Content = _isBatchFolderMode ? "Overwrite original files" : "Overwrite original file",
            Margin = new Thickness(0, 2, 0, 12),
            Visibility = canOverwrite ? Visibility.Visible : Visibility.Collapsed,
        };
        _overwriteBox.Checked += (_, _) =>
        {
            _outputPathBox.Text = _isBatchFolderMode ? "(Overwrite originals in place)" : _inputPath;
            _outputPathBox.IsEnabled = false;
        };
        _overwriteBox.Unchecked += (_, _) =>
        {
            _outputPathBox.IsEnabled = true;
            _outputPathBox.Text = GetDefaultOutput();
        };
        root.Children.Add(_overwriteBox);

        // Progress & animated success banner
        _progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            Height = 4,
            Foreground = new SolidColorBrush(Color.FromRgb(16, 124, 65)),
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 10),
        };
        root.Children.Add(_progressBar);

        _checkmarkPath = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 4.5,10.5 L 8.5,14.5 L 15.5,6.5"),
            Stroke = Brushes.White,
            StrokeThickness = 2.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeDashArray = new DoubleCollection([20, 20]),
            StrokeDashOffset = 20,
        };

        var checkCircle = new Grid
        {
            Width = 20,
            Height = 20,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        checkCircle.Children.Add(new Ellipse
        {
            Fill = new SolidColorBrush(Color.FromRgb(16, 124, 65)),
        });
        checkCircle.Children.Add(_checkmarkPath);

        _successText = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontWeight = FontWeights.Medium,
            TextWrapping = TextWrapping.Wrap,
        };

        var successRow = new Grid();
        successRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        successRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(checkCircle, 0);
        Grid.SetColumn(_successText, 1);
        successRow.Children.Add(checkCircle);
        successRow.Children.Add(_successText);

        _successBanner = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromArgb(28, 46, 160, 67)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, 46, 160, 67)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 10),
            Visibility = Visibility.Collapsed,
            Child = successRow,
        };
        root.Children.Add(_successBanner);

        _statusText = new TextBlock
        {
            Visibility = Visibility.Collapsed,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };
        root.Children.Add(_statusText);

        // Footer buttons
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0),
        };

        _openFolderButton = new Button
        {
            Content = "Open Folder",
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 8, 0),
            Visibility = Visibility.Collapsed,
        };
        _openFolderButton.Click += (_, _) =>
        {
            if (string.IsNullOrEmpty(_lastSavedPath))
            {
                return;
            }

            if (File.Exists(_lastSavedPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_lastSavedPath}\"") { UseShellExecute = true });
            }
            else if (Directory.Exists(_lastSavedPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_lastSavedPath}\"") { UseShellExecute = true });
            }
        };

        _copyFileButton = new Button
        {
            Content = "Copy File",
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 8, 0),
            Visibility = Visibility.Collapsed,
        };
        _copyFileButton.Click += async (_, _) =>
        {
            if (string.IsNullOrEmpty(_lastSavedPath) || !File.Exists(_lastSavedPath))
            {
                return;
            }

            try
            {
                Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { _lastSavedPath });
                _copyFileButton.Content = "✓ Copied";
                await Task.Delay(1400);
                _copyFileButton.Content = "Copy File";
            }
            catch
            {
                ShowStatus("Clipboard is busy — please try copying again.", isError: true);
            }
        };

        _cancelButton = new Button
        {
            Content = "Cancel",
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(0, 0, 8, 0),
            IsCancel = true,
        };
        _cancelButton.Click += (_, _) =>
        {
            _cts?.Cancel();
            Close();
        };

        _saveButton = new Button
        {
            Content = "Save",
            Padding = new Thickness(20, 7, 20, 7),
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(16, 124, 65)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(16, 124, 65)),
            IsDefault = true,
        };
        _saveButton.Click += OnSaveClicked;

        footer.Children.Add(_copyFileButton);
        footer.Children.Add(_openFolderButton);
        footer.Children.Add(_cancelButton);
        footer.Children.Add(_saveButton);
        root.Children.Add(footer);

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = root,
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _cts?.Cancel();
                Close();
            }
        };
        Closed += (_, _) =>
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _previewCts?.Cancel();
            _previewCts?.Dispose();
        };
    }

    private StackPanel BuildOptionControl(ToolOptionDescriptor option)
    {
        var container = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };

        switch (option.Kind)
        {
            case ToolOptionKind.Slider:
            {
                var header = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
                var label = new TextBlock { Text = option.Label, FontWeight = FontWeights.Medium };
                var initial = ResolveInitialInt(option);

                var valueText = new TextBlock
                {
                    Text = initial.ToString(CultureInfo.InvariantCulture),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Opacity = 0.85,
                    FontWeight = FontWeights.Medium,
                };
                DockPanel.SetDock(valueText, Dock.Right);

                header.Children.Add(valueText);
                header.Children.Add(label);

                var slider = new Slider
                {
                    Minimum = option.Min,
                    Maximum = option.Max,
                    TickFrequency = option.Step,
                    IsSnapToTickEnabled = true,
                    IsMoveToPointEnabled = true,
                    Value = initial,
                };

                if (option.ShowQualityZones)
                {
                    slider.Template = CreateQualityZoneSliderTemplate();
                    slider.Margin = new Thickness(0, 4, 0, 4);
                }

                slider.ValueChanged += (_, e) =>
                {
                    var rounded = (int)Math.Round(e.NewValue);
                    valueText.Text = rounded.ToString(CultureInfo.InvariantCulture);
                    if (!_isSyncingPreset
                        && !string.IsNullOrEmpty(option.SyncWithDropdownId)
                        && !string.IsNullOrEmpty(option.CustomChoiceName)
                        && _dropdownControls.TryGetValue(option.SyncWithDropdownId, out var linkedCombo))
                    {
                        _isSyncingPreset = true;
                        linkedCombo.SelectedItem = option.CustomChoiceName;
                        _isSyncingPreset = false;
                    }
                    if (!_isSyncingPreset
                        && option.ShowQualityZones
                        && _textControls.TryGetValue("targetSizeValue", out var targetBox)
                        && !string.IsNullOrEmpty(targetBox.Text))
                    {
                        _isSyncingPreset = true;
                        targetBox.Text = string.Empty;
                        _isSyncingPreset = false;
                    }
                    OnOptionChanged();
                };

                if (!string.IsNullOrEmpty(option.SyncWithDropdownId))
                {
                    if (!_linkedSliders.TryGetValue(option.SyncWithDropdownId, out var list))
                    {
                        list = [];
                        _linkedSliders[option.SyncWithDropdownId] = list;
                    }
                    list.Add((option, slider));
                }

                container.Children.Add(header);
                container.Children.Add(slider);

                if (option.ShowQualityZones)
                {
                    var labelsGrid = new Grid { Margin = new Thickness(2, 0, 2, 0) };
                    labelsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    labelsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    labelsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var l1 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
                    l1.Children.Add(new TextBlock { Text = "High Compression", FontSize = 10.5, FontWeight = FontWeights.Medium, Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113)) });
                    l1.Children.Add(new TextBlock { Text = "Smaller Size", FontSize = 9.5, Opacity = 0.65 });

                    var l2 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    l2.Children.Add(new TextBlock { Text = "Balanced", FontSize = 10.5, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36)) });

                    var l3 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
                    l3.Children.Add(new TextBlock { Text = "Low Compression", FontSize = 10.5, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Right, Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128)) });
                    l3.Children.Add(new TextBlock { Text = "Larger Size", FontSize = 9.5, Opacity = 0.65, HorizontalAlignment = HorizontalAlignment.Right });

                    Grid.SetColumn(l1, 0);
                    Grid.SetColumn(l2, 1);
                    Grid.SetColumn(l3, 2);
                    labelsGrid.Children.Add(l1);
                    labelsGrid.Children.Add(l2);
                    labelsGrid.Children.Add(l3);
                    container.Children.Add(labelsGrid);
                }

                _optionReaders[option.Id] = () => (int)Math.Round(slider.Value);
                break;
            }

            case ToolOptionKind.Segmented:
            {
                var choices = option.Choices ?? [];
                var selected = ResolveInitialString(option) ?? (choices.Count > 0 ? choices[0] : string.Empty);

                if (_tool is IToolPreview && _rightEstimateText is null)
                {
                    var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                    headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    if (!string.IsNullOrWhiteSpace(option.Label))
                    {
                        var lbl = new TextBlock
                        {
                            Text = option.Label,
                            FontWeight = FontWeights.Medium,
                            VerticalAlignment = VerticalAlignment.Center,
                        };
                        Grid.SetColumn(lbl, 0);
                        headerGrid.Children.Add(lbl);
                    }

                    _rightEstimateText = new TextBlock
                    {
                        Text = "Calculating...",
                        VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 12,
                        Opacity = 0.85,
                    };
                    Grid.SetColumn(_rightEstimateText, 1);
                    headerGrid.Children.Add(_rightEstimateText);
                    container.Children.Add(headerGrid);
                }
                else if (!string.IsNullOrWhiteSpace(option.Label))
                {
                    container.Children.Add(new TextBlock
                    {
                        Text = option.Label,
                        FontWeight = FontWeights.Medium,
                        Margin = new Thickness(0, 0, 0, 6),
                    });
                }

                var track = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(35, 128, 128, 128)),
                    Background = new SolidColorBrush(Color.FromArgb(16, 128, 128, 128)),
                    Padding = new Thickness(3),
                };

                var segGrid = new Grid();
                var buttons = new List<(string Choice, Button Btn)>();

                void RefreshSegments()
                {
                    foreach (var (choice, btn) in buttons)
                    {
                        var isActive = string.Equals(choice, selected, StringComparison.OrdinalIgnoreCase);
                        btn.Background = isActive
                            ? new SolidColorBrush(Color.FromArgb(55, 128, 128, 128))
                            : Brushes.Transparent;
                        btn.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
                        btn.Opacity = isActive ? 1.0 : 0.78;
                    }
                }

                for (var i = 0; i < choices.Count; i++)
                {
                    segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var choice = choices[i];
                    var segBtn = new Button
                    {
                        Content = choice,
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(10, 6, 10, 6),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Center,
                        Cursor = System.Windows.Input.Cursors.Hand,
                    };
                    segBtn.Click += (_, _) =>
                    {
                        if (string.Equals(selected, choice, StringComparison.OrdinalIgnoreCase))
                        {
                            return;
                        }
                        selected = choice;
                        RefreshSegments();
                        RefreshDefaultOutputPathIfAuto();
                        OnOptionChanged();
                    };
                    Grid.SetColumn(segBtn, i);
                    segGrid.Children.Add(segBtn);
                    buttons.Add((choice, segBtn));
                }

                RefreshSegments();
                track.Child = segGrid;
                container.Children.Add(track);
                _optionReaders[option.Id] = () => selected;
                break;
            }

            case ToolOptionKind.Dropdown:
            {
                container.Children.Add(new TextBlock
                {
                    Text = option.Label,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(0, 0, 0, 4),
                });
                var combo = new ComboBox
                {
                    ItemsSource = option.Choices ?? [],
                    SelectedItem = ResolveInitialString(option),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                if (combo.SelectedIndex < 0 && combo.Items.Count > 0)
                {
                    combo.SelectedIndex = 0;
                }

                _dropdownControls[option.Id] = combo;
                combo.SelectionChanged += (_, _) =>
                {
                    if (!_isSyncingPreset
                        && combo.SelectedItem?.ToString() is { } selected
                        && _linkedSliders.TryGetValue(option.Id, out var linked))
                    {
                        _isSyncingPreset = true;
                        foreach (var (sliderOpt, sliderCtrl) in linked)
                        {
                            if (sliderOpt.PresetValues is not null
                                && sliderOpt.PresetValues.TryGetValue(selected, out var targetVal))
                            {
                                sliderCtrl.Value = targetVal;
                            }
                        }
                        _isSyncingPreset = false;
                    }
                    RefreshDefaultOutputPathIfAuto();
                    OnOptionChanged();
                };

                if (_tool is IToolPreview && _rightEstimateText is null && _tool.Options.Count > 0 && _tool.Options[0].Id == option.Id)
                {
                    combo.MinWidth = 170;
                    var row = new Grid();
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    Grid.SetColumn(combo, 0);
                    _rightEstimateText = new TextBlock
                    {
                        Text = "Calculating...",
                        VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128)),
                        TextAlignment = TextAlignment.Right,
                    };
                    Grid.SetColumn(_rightEstimateText, 2);

                    row.Children.Add(combo);
                    row.Children.Add(_rightEstimateText);
                    container.Children.Add(row);
                }
                else
                {
                    container.Children.Add(combo);
                }
                _optionReaders[option.Id] = () => combo.SelectedItem?.ToString();
                break;
            }

            case ToolOptionKind.Toggle:
            {
                var check = new CheckBox
                {
                    Content = option.Label,
                    IsChecked = ResolveInitialBool(option),
                };
                check.Checked += (_, _) => OnOptionChanged();
                check.Unchecked += (_, _) => OnOptionChanged();
                container.Children.Add(check);
                _toggleControls[option.Id] = check;
                _optionReaders[option.Id] = () => check.IsChecked == true;
                break;
            }

            case ToolOptionKind.Info:
            {
                var infoBorder = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(Color.FromArgb(18, 128, 128, 128)),
                    Padding = new Thickness(10, 8, 10, 8),
                    Child = new TextBlock
                    {
                        Text = option.Label,
                        TextWrapping = TextWrapping.Wrap,
                        Opacity = 0.85,
                        FontSize = 12.5,
                    },
                };
                container.Children.Add(infoBorder);
                break;
            }

            case ToolOptionKind.ActionSequence:
            {
                var sequence = new List<string>();
                var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                var label = new TextBlock { Text = option.Label, FontWeight = FontWeights.Medium };
                var resetBtn = new Button
                {
                    Content = "Reset",
                    Padding = new Thickness(8, 2, 8, 2),
                    FontSize = 11.5,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Visibility = Visibility.Collapsed,
                };
                DockPanel.SetDock(resetBtn, Dock.Right);
                header.Children.Add(resetBtn);
                header.Children.Add(label);
                container.Children.Add(header);

                var choices = option.Choices ?? [];
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var rowCount = (choices.Count + 1) / 2;
                for (var r = 0; r < rowCount; r++)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                }

                for (var idx = 0; idx < choices.Count; idx++)
                {
                    var choice = choices[idx];
                    var btn = new Button
                    {
                        Content = choice,
                        Padding = new Thickness(10, 7, 10, 7),
                        Margin = new Thickness(0, 0, 0, idx / 2 < rowCount - 1 ? 8 : 0),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                    };
                    btn.Click += (_, _) =>
                    {
                        sequence.Add(choice);
                        resetBtn.Visibility = Visibility.Visible;
                        RefreshOptionVisibility();
                        SchedulePreviewRefresh(immediate: true);
                    };

                    Grid.SetRow(btn, idx / 2);
                    Grid.SetColumn(btn, (idx % 2) * 2);
                    grid.Children.Add(btn);
                }

                resetBtn.Click += (_, _) =>
                {
                    sequence.Clear();
                    resetBtn.Visibility = Visibility.Collapsed;
                    RefreshOptionVisibility();
                    SchedulePreviewRefresh(immediate: true);
                };

                container.Children.Add(grid);
                _optionReaders[option.Id] = () => string.Join("|", sequence);
                break;
            }

            case ToolOptionKind.Password:
            {
                container.Children.Add(new TextBlock
                {
                    Text = option.Label,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(0, 0, 0, 4),
                });

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var passwordBox = new PasswordBox
                {
                    Padding = new Thickness(8, 5, 8, 5),
                    Password = option.DefaultValue?.ToString() ?? string.Empty,
                };
                var revealBox = new TextBox
                {
                    Padding = new Thickness(8, 5, 8, 5),
                    Visibility = Visibility.Collapsed,
                };
                var isRevealed = false;

                passwordBox.PasswordChanged += (_, _) =>
                {
                    if (!isRevealed)
                    {
                        OnOptionChanged();
                    }
                };
                revealBox.TextChanged += (_, _) =>
                {
                    if (isRevealed)
                    {
                        passwordBox.Password = revealBox.Text;
                        OnOptionChanged();
                    }
                };

                var toggleBtn = new Button
                {
                    Content = "Show",
                    Margin = new Thickness(6, 0, 0, 0),
                    Padding = new Thickness(10, 4, 10, 4),
                };
                toggleBtn.Click += (_, _) =>
                {
                    isRevealed = !isRevealed;
                    if (isRevealed)
                    {
                        revealBox.Text = passwordBox.Password;
                        passwordBox.Visibility = Visibility.Collapsed;
                        revealBox.Visibility = Visibility.Visible;
                        toggleBtn.Content = "Hide";
                    }
                    else
                    {
                        passwordBox.Password = revealBox.Text;
                        revealBox.Visibility = Visibility.Collapsed;
                        passwordBox.Visibility = Visibility.Visible;
                        toggleBtn.Content = "Show";
                    }
                };

                Grid.SetColumn(passwordBox, 0);
                Grid.SetColumn(revealBox, 0);
                Grid.SetColumn(toggleBtn, 1);
                grid.Children.Add(passwordBox);
                grid.Children.Add(revealBox);
                grid.Children.Add(toggleBtn);
                container.Children.Add(grid);

                _optionReaders[option.Id] = () => isRevealed ? revealBox.Text : passwordBox.Password;
                break;
            }

            case ToolOptionKind.Text:
            default:
            {
                container.Children.Add(new TextBlock
                {
                    Text = option.Label,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(0, 0, 0, 4),
                });
                var box = new TextBox { Text = ResolveInitialString(option) ?? string.Empty };
                if (!string.IsNullOrWhiteSpace(option.Description))
                {
                    var textHost = new Grid();
                    var placeholder = new TextBlock
                    {
                        Text = option.Description,
                        Opacity = 0.45,
                        Margin = new Thickness(10, 0, 10, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        IsHitTestVisible = false,
                        Visibility = string.IsNullOrEmpty(box.Text) ? Visibility.Visible : Visibility.Collapsed,
                    };
                    box.TextChanged += (_, _) =>
                    {
                        placeholder.Visibility = string.IsNullOrEmpty(box.Text) ? Visibility.Visible : Visibility.Collapsed;
                        if (!_isSyncingPreset)
                        {
                            OnOptionChanged();
                        }
                    };
                    textHost.Children.Add(box);
                    textHost.Children.Add(placeholder);
                    container.Children.Add(textHost);
                }
                else
                {
                    box.TextChanged += (_, _) => OnOptionChanged();
                    container.Children.Add(box);
                }
                _textControls[option.Id] = box;
                _optionReaders[option.Id] = () => box.Text;
                break;
            }
        }

        return container;
    }

    private static ControlTemplate CreateQualityZoneSliderTemplate()
    {
        const string xaml = """
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="Slider">
                <Grid VerticalAlignment="Center" MinHeight="22">
                    <Border Height="6" CornerRadius="3" VerticalAlignment="Center" Margin="2,0">
                        <Border.Background>
                            <LinearGradientBrush StartPoint="0,0" EndPoint="1,0">
                                <GradientStop Color="#EF4444" Offset="0.00" />
                                <GradientStop Color="#EF4444" Offset="0.32" />
                                <GradientStop Color="#F59E0B" Offset="0.34" />
                                <GradientStop Color="#F59E0B" Offset="0.65" />
                                <GradientStop Color="#22C55E" Offset="0.67" />
                                <GradientStop Color="#22C55E" Offset="1.00" />
                            </LinearGradientBrush>
                        </Border.Background>
                    </Border>
                    <Track x:Name="PART_Track">
                        <Track.DecreaseRepeatButton>
                            <RepeatButton Command="Slider.DecreaseLarge" Focusable="False" Opacity="0" Background="Transparent" />
                        </Track.DecreaseRepeatButton>
                        <Track.IncreaseRepeatButton>
                            <RepeatButton Command="Slider.IncreaseLarge" Focusable="False" Opacity="0" Background="Transparent" />
                        </Track.IncreaseRepeatButton>
                        <Track.Thumb>
                            <Thumb Width="18" Height="18" Cursor="Hand">
                                <Thumb.Template>
                                    <ControlTemplate TargetType="Thumb">
                                        <Grid>
                                            <Ellipse Fill="#F8FAFC" Stroke="#1E293B" StrokeThickness="2" />
                                            <Ellipse Width="6" Height="6" Fill="#1E293B" />
                                        </Grid>
                                    </ControlTemplate>
                                </Thumb.Template>
                            </Thumb>
                        </Track.Thumb>
                    </Track>
                </Grid>
            </ControlTemplate>
            """;
        return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Dispose();
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = null;
    }

    private void AttachImageResizeAspectSync()
    {
        if (!string.Equals(_tool.Id, "image.resize", StringComparison.OrdinalIgnoreCase)
            || _inputPaths.Count != 1
            || !_textControls.TryGetValue("maxWidth", out var widthBox)
            || !_textControls.TryGetValue("maxHeight", out var heightBox)
            || !_toggleControls.TryGetValue("keepAspect", out var aspectCheck))
        {
            return;
        }

        int origW = 0;
        int origH = 0;
        var isSyncing = false;

        Loaded += async (_, _) =>
        {
            try
            {
                await using var fs = new FileStream(_inputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var ras = fs.AsRandomAccessStream();
                var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras);
                if (decoder.PixelWidth > 0 && decoder.PixelHeight > 0)
                {
                    origW = (int)decoder.PixelWidth;
                    origH = (int)decoder.PixelHeight;
                    isSyncing = true;
                    widthBox.Text = origW.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    heightBox.Text = origH.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    isSyncing = false;
                }
            }
            catch
            {
                // Keep default dimensions if header identify fails.
            }
        };

        widthBox.TextChanged += (_, _) =>
        {
            if (isSyncing || aspectCheck.IsChecked != true || origW <= 0 || origH <= 0)
            {
                return;
            }
            if (int.TryParse(widthBox.Text.Trim(), out var w) && w > 0)
            {
                isSyncing = true;
                heightBox.Text = Math.Max(1, (int)Math.Round(w * (double)origH / origW))
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
                isSyncing = false;
            }
        };

        heightBox.TextChanged += (_, _) =>
        {
            if (isSyncing || aspectCheck.IsChecked != true || origW <= 0 || origH <= 0)
            {
                return;
            }
            if (int.TryParse(heightBox.Text.Trim(), out var h) && h > 0)
            {
                isSyncing = true;
                widthBox.Text = Math.Max(1, (int)Math.Round(h * (double)origW / origH))
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
                isSyncing = false;
            }
        };

        aspectCheck.Checked += (_, _) =>
        {
            if (isSyncing || origW <= 0 || origH <= 0)
            {
                return;
            }
            if (int.TryParse(widthBox.Text.Trim(), out var w) && w > 0)
            {
                isSyncing = true;
                heightBox.Text = Math.Max(1, (int)Math.Round(w * (double)origH / origW))
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
                isSyncing = false;
            }
        };
    }

    private string? ResolveInitialString(ToolOptionDescriptor option)
    {
        if (option.Kind is not ToolOptionKind.Password
            && !(string.Equals(_tool.Id, "image.resize", StringComparison.OrdinalIgnoreCase)
                && (string.Equals(option.Id, "maxWidth", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(option.Id, "maxHeight", StringComparison.OrdinalIgnoreCase)))
            && _settings.GetToolPreference(_tool.Id, option.Id) is { } saved)
        {
            return saved;
        }
        return option.DefaultValue?.ToString();
    }

    private int ResolveInitialInt(ToolOptionDescriptor option)
    {
        if (_settings.GetToolPreference(_tool.Id, option.Id) is { } saved
            && int.TryParse(saved, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        {
            return Math.Clamp(parsed, (int)option.Min, (int)option.Max);
        }
        return option.DefaultValue is int i ? i : (int)option.Min;
    }

    private bool ResolveInitialBool(ToolOptionDescriptor option)
    {
        if (_settings.GetToolPreference(_tool.Id, option.Id) is { } saved
            && bool.TryParse(saved, out var parsed))
        {
            return parsed;
        }
        return option.DefaultValue is true;
    }

    private void OnOptionChanged()
    {
        _saveButton.Content = "Save";
        RefreshOptionVisibility();
        RefreshDefaultOutputPathIfAuto();
        SchedulePreviewRefresh();
    }

    private void RefreshOptionVisibility()
    {
        if (_optionControls.Count == 0)
        {
            return;
        }

        var current = ReadCurrentOptions();
        foreach (var (option, element) in _optionControls)
        {
            var visible = option.VisibleWhen is null || option.VisibleWhen(current);
            element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private string GetDefaultOutput()
    {
        var opts = ReadCurrentOptions();
        return _inputPaths.Count > 1 && _tool is IBatchTool batchTool
            ? batchTool.GetDefaultBatchOutputPath(_inputPaths, opts)
            : _tool.GetDefaultOutputPath(_inputPath, opts);
    }

    private void RefreshDefaultOutputPathIfAuto()
    {
        if (_overwriteBox.IsChecked == true)
        {
            return;
        }

        _outputPathBox.Text = GetDefaultOutput();
    }

    private Dictionary<string, object?> ReadCurrentOptions()
    {
        var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, reader) in _optionReaders)
        {
            dict[key] = reader();
        }
        dict["__hasImages"] = _inputPaths.Any(p => !string.Equals(Path.GetExtension(p), ".pdf", StringComparison.OrdinalIgnoreCase));
        dict["__hasSvg"] = _inputPaths.Any(p => string.Equals(Path.GetExtension(p), ".svg", StringComparison.OrdinalIgnoreCase));
        if (_tool is IMetadataInspector && _metadataChecks.Count > 0)
        {
            dict["__removeMetadataKeys"] = string.Join(
                ",",
                _metadataChecks.Where(m => m.Check.IsChecked == true).Select(m => m.Key));
        }
        return dict;
    }

    private async void LoadChecksumsAsync(IChecksumInspector inspector)
    {
        if (_checksumListPanel is null)
        {
            return;
        }

        try
        {
            var entries = await Task.Run(() => inspector.ComputeChecksumsAsync(_inputPath));
            _computedChecksums = entries.ToList();
            _checksumListPanel.Children.Clear();

            foreach (var entry in entries)
            {
                var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var algoText = new TextBlock
                {
                    Text = entry.Algorithm,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var hashBox = new TextBox
                {
                    Text = entry.Value,
                    IsReadOnly = true,
                    BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11.5,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 6, 0),
                };
                var copyBtn = new Button
                {
                    Content = "Copy",
                    Padding = new Thickness(8, 2, 8, 2),
                    FontSize = 11,
                };
                var hashValue = entry.Value;
                copyBtn.Click += async (_, _) =>
                {
                    try
                    {
                        Clipboard.SetText(hashValue);
                        copyBtn.Content = "Copied";
                        await Task.Delay(1200);
                        copyBtn.Content = "Copy";
                    }
                    catch
                    {
                        ShowStatus("Clipboard is busy — please try copying again.", isError: true);
                    }
                };

                Grid.SetColumn(algoText, 0);
                Grid.SetColumn(hashBox, 1);
                Grid.SetColumn(copyBtn, 2);
                row.Children.Add(algoText);
                row.Children.Add(hashBox);
                row.Children.Add(copyBtn);
                _checksumListPanel.Children.Add(row);
            }

            UpdateChecksumVerification();
        }
        catch (Exception ex)
        {
            _checksumListPanel.Children.Clear();
            _checksumListPanel.Children.Add(new TextBlock
            {
                Text = $"Could not compute checksums: {ex.Message}",
                Foreground = Brushes.IndianRed,
                FontSize = 12,
            });
        }
    }

    private void UpdateChecksumVerification()
    {
        if (_checksumVerifyBox is null || _checksumVerifyResult is null)
        {
            return;
        }

        var expected = _checksumVerifyBox.Text.Trim();
        if (string.IsNullOrEmpty(expected) || _computedChecksums.Count == 0)
        {
            _checksumVerifyResult.Visibility = Visibility.Collapsed;
            return;
        }

        var match = _computedChecksums.FirstOrDefault(e =>
            string.Equals(e.Value, expected, StringComparison.OrdinalIgnoreCase));

        _checksumVerifyResult.Visibility = Visibility.Visible;
        if (match is not null)
        {
            _checksumVerifyResult.Text = $"✓ Matches {match.Algorithm}";
            _checksumVerifyResult.Foreground = new SolidColorBrush(Color.FromRgb(16, 124, 65));
        }
        else
        {
            _checksumVerifyResult.Text = "✕ Does not match any computed hash";
            _checksumVerifyResult.Foreground = Brushes.IndianRed;
        }
    }

    private async void LoadMetadataChecklistAsync(IMetadataInspector inspector)
    {
        if (_metadataListPanel is null || _metadataStatusText is null)
        {
            return;
        }

        try
        {
            var items = await Task.Run(() => inspector.InspectMetadataAsync(_inputPath));
            _metadataListPanel.Children.Clear();
            _metadataChecks.Clear();

            if (items.Count == 0)
            {
                _metadataListPanel.Children.Add(new TextBlock
                {
                    Text = "No metadata found in this file.",
                    Opacity = 0.75,
                    FontSize = 12.5,
                });
                return;
            }

            foreach (var item in items)
            {
                var labelText = new TextBlock
                {
                    Text = $"{item.Label}: ",
                    FontWeight = FontWeights.Medium,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var valueText = new TextBlock
                {
                    Text = item.ValuePreview,
                    Opacity = 0.8,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var contentPanel = new StackPanel { Orientation = Orientation.Horizontal };
                contentPanel.Children.Add(labelText);
                contentPanel.Children.Add(valueText);

                var check = new CheckBox
                {
                    Content = contentPanel,
                    IsChecked = item.RemoveByDefault,
                    Margin = new Thickness(0, 3, 0, 3),
                };

                void UpdateStrike()
                {
                    var remove = check.IsChecked == true;
                    var deco = remove ? TextDecorations.Strikethrough : null;
                    labelText.TextDecorations = deco;
                    valueText.TextDecorations = deco;
                    contentPanel.Opacity = remove ? 0.6 : 1.0;
                }

                UpdateStrike();
                check.Checked += (_, _) => { UpdateStrike(); _saveButton.Content = "Save"; };
                check.Unchecked += (_, _) => { UpdateStrike(); _saveButton.Content = "Save"; };

                _metadataChecks.Add((item.Key, check));
                _metadataListPanel.Children.Add(check);
            }
        }
        catch
        {
            _metadataStatusText.Text = "Could not inspect metadata.";
        }
    }

    private void OnBrowseClicked(object sender, RoutedEventArgs e)
    {
        var current = _outputPathBox.Text;
        if (_isFolderOutputMode)
        {
            var folderDialog = new OpenFolderDialog
            {
                InitialDirectory = Directory.Exists(current) ? current : Path.GetDirectoryName(_inputPath),
            };
            if (folderDialog.ShowDialog(this) == true)
            {
                _overwriteBox.IsChecked = false;
                _outputPathBox.IsEnabled = true;
                _outputPathBox.Text = folderDialog.FolderName;
            }
            return;
        }

        var ext = Path.GetExtension(current);
        var dialog = new SaveFileDialog
        {
            InitialDirectory = Path.GetDirectoryName(current),
            FileName = Path.GetFileName(current),
            DefaultExt = ext,
            Filter = $"*{ext}|*{ext}|All files (*.*)|*.*",
        };

        if (dialog.ShowDialog(this) == true)
        {
            _overwriteBox.IsChecked = false;
            _outputPathBox.IsEnabled = true;
            _outputPathBox.Text = dialog.FileName;
        }
    }

    private async void OnSaveClicked(object sender, RoutedEventArgs e)
    {
        var outputPath = _outputPathBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            ShowStatus("Please choose an output file path.", isError: true);
            return;
        }

        _saveButton.IsEnabled = false;
        _saveButton.Content = "Saving...";
        _successBanner.Visibility = Visibility.Collapsed;
        _statusText.Visibility = Visibility.Collapsed;
        _progressBar.Visibility = Visibility.Visible;
        _progressBar.Value = 0.08;
        _openFolderButton.Visibility = Visibility.Collapsed;
        _copyFileButton.Visibility = Visibility.Collapsed;

        _cts = new CancellationTokenSource();
        var options = ReadCurrentOptions();
        options["__overwrite"] = _overwriteBox.IsChecked == true;
        if (_computedChecksums.Count > 0)
        {
            options["__precomputedChecksums"] = _computedChecksums;
        }
        var progress = new Progress<double>(p => _progressBar.Value = Math.Clamp(p, 0, 1));

        try
        {
            var result = await Task.Run(
                () => _inputPaths.Count > 1 && _tool is IBatchTool batchTool
                    ? batchTool.ExecuteBatchAsync(_inputPaths, outputPath, options, progress, _cts.Token)
                    : _tool.ExecuteAsync(_inputPath, outputPath, options, progress, _cts.Token),
                _cts.Token);

            _progressBar.Visibility = Visibility.Collapsed;

            if (result.Success && result.OutputPath is not null)
            {
                _lastSavedPath = result.OutputPath;
                if (result.OriginalBytes > 0 && result.OutputBytes == result.OriginalBytes && _tool.Id == "image.compress")
                {
                    ShowSuccessAnimation($"Already optimal • Kept original ({FormatBytes(result.OriginalBytes)})");
                }
                else
                {
                    var delta = result.SavedPercent >= 0
                        ? $"{result.SavedPercent:F1}% smaller"
                        : $"{Math.Abs(result.SavedPercent):F1}% larger";
                    var successMsg = $"Saved • {FormatBytes(result.OriginalBytes)} → {FormatBytes(result.OutputBytes)} ({delta})";
                    if (!string.IsNullOrWhiteSpace(result.Notice))
                    {
                        successMsg += $" • {result.Notice}";
                    }
                    ShowSuccessAnimation(successMsg);
                }
                _saveButton.Content = "✓ Saved";
                _openFolderButton.Visibility = Visibility.Visible;
                _copyFileButton.Visibility = File.Exists(_lastSavedPath) ? Visibility.Visible : Visibility.Collapsed;
                _cancelButton.Content = "Close";
                _settings.SetToolPreferences(_tool.Id, _tool.Options, options);
                _settings.Save();
                RefreshDefaultOutputPathIfAuto();
            }
            else
            {
                _saveButton.Content = "Save";
                var msg = result.ErrorMessage ?? "Operation failed.";
                Totool.Core.Diagnostics.ErrorLogStore.Log("Tool.Execute", msg, _tool.Id, Path.GetExtension(_inputPath));
                ShowStatus(msg, isError: true);
            }
        }
        catch (OperationCanceledException)
        {
            _progressBar.Visibility = Visibility.Collapsed;
            _saveButton.Content = "Save";
            ShowStatus("Cancelled.", isError: false);
        }
        catch (Exception ex)
        {
            _progressBar.Visibility = Visibility.Collapsed;
            _saveButton.Content = "Save";
            Totool.Core.Diagnostics.ErrorLogStore.Log("Tool.Execute", ex.Message, _tool.Id, Path.GetExtension(_inputPath), ex);
            ShowStatus(ex.Message, isError: true);
        }
        finally
        {
            _saveButton.IsEnabled = true;
        }
    }

    private void ShowSuccessAnimation(string message)
    {
        _statusText.Visibility = Visibility.Collapsed;
        _successText.Text = message;
        _successBanner.Opacity = 0;
        _successBanner.Visibility = Visibility.Visible;
        _checkmarkPath.StrokeDashOffset = 20;

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180));
        _successBanner.BeginAnimation(OpacityProperty, fadeIn);

        var drawCheck = new DoubleAnimation(20, 0, TimeSpan.FromMilliseconds(280))
        {
            BeginTime = TimeSpan.FromMilliseconds(60),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        _checkmarkPath.BeginAnimation(System.Windows.Shapes.Path.StrokeDashOffsetProperty, drawCheck);
    }

    private void ShowStatus(string message, bool isError, bool isSuccess = false)
    {
        _statusText.Text = message;
        if (isError)
        {
            _statusText.Foreground = Brushes.IndianRed;
        }
        else if (isSuccess)
        {
            _statusText.Foreground = new SolidColorBrush(Color.FromRgb(46, 160, 67));
        }
        else
        {
            _statusText.ClearValue(TextBlock.ForegroundProperty);
        }
        _statusText.Visibility = Visibility.Visible;
    }

    private void UpdateOutputSummaryNameOnly(string? extraDetails = null)
    {
        if (_rightEstimateText is not null && extraDetails is not null)
        {
            _rightEstimateText.Text = extraDetails;
            if (extraDetails.StartsWith("Already optimal", StringComparison.OrdinalIgnoreCase))
            {
                _rightEstimateText.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
            }
            else
            {
                _rightEstimateText.ClearValue(TextBlock.ForegroundProperty);
            }
        }
    }

    private async void SchedulePreviewRefresh(bool immediate = false)
    {
        if (_tool is not IToolPreview previewTool)
        {
            return;
        }

        _previewCts?.Cancel();
        _previewCts?.Dispose();
        var cts = new CancellationTokenSource();
        _previewCts = cts;

        var options = ReadCurrentOptions();
        UpdateOutputSummaryNameOnly("Calculating...");

        try
        {
            if (!immediate)
            {
                await Task.Delay(250, cts.Token);
            }

            var result = await Task.Run(
                () => _inputPaths.Count > 1
                    ? previewTool.GenerateBatchPreviewAsync(_inputPaths, options, cts.Token)
                    : previewTool.GeneratePreviewAsync(_inputPath, options, cts.Token),
                cts.Token);

            if (cts.IsCancellationRequested || result is null)
            {
                return;
            }

            if (_rightEstimateText is not null)
            {
                UpdateOutputSummaryNameOnly(result.SummaryText);
            }
            else if (!string.IsNullOrWhiteSpace(result.SummaryText) && _successBanner.Visibility != Visibility.Visible)
            {
                ShowStatus(result.SummaryText, isError: false);
            }
            if (_previewImage is not null && result.PreviewImageBytes is { Length: > 0 } bytes)
            {
                var bitmap = new BitmapImage();
                using var ms = new MemoryStream(bytes);
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = ms;
                bitmap.EndInit();
                bitmap.Freeze();
                _previewImage.Source = bitmap;
                _previewImage.Visibility = Visibility.Visible;
                if (_previewSkeleton is not null)
                {
                    _previewSkeleton.Visibility = Visibility.Collapsed;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer setting change
        }
        catch (Exception ex)
        {
            Totool.Core.Diagnostics.ErrorLogStore.Log("Tool.Preview", ex.Message, _tool.Id, Path.GetExtension(_inputPath), ex);
            UpdateOutputSummaryNameOnly();
        }
    }

    private void RebuildReorderList()
    {
        if (_reorderListPanel is null)
        {
            return;
        }

        _reorderListPanel.Children.Clear();
        for (var i = 0; i < _inputPaths.Count; i++)
        {
            var index = i;
            var path = _inputPaths[i];
            var fileInfo = new FileInfo(path);

            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Handle
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Thumbnail
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Name & size
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Up/Down/Remove

            var handle = new TextBlock
            {
                Text = "⋮⋮",
                Opacity = 0.5,
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0),
                Cursor = Cursors.SizeAll,
            };
            Grid.SetColumn(handle, 0);

            var thumbBorder = new Border
            {
                Width = 34,
                Height = 44,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromArgb(24, 128, 128, 128)),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var thumbImage = new Image
            {
                Stretch = Stretch.Uniform,
            };
            thumbBorder.Child = thumbImage;
            Grid.SetColumn(thumbBorder, 1);

            if (_thumbnailCache.TryGetValue(path, out var cachedThumb))
            {
                thumbImage.Source = cachedThumb;
            }
            else
            {
                _ = Task.Run(() => ShellThumbnailHelper.TryGetThumbnail(path, 68, 88)).ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully && t.Result is { } bmp)
                    {
                        _thumbnailCache[path] = bmp;
                        Dispatcher.InvokeAsync(() => thumbImage.Source = bmp);
                    }
                }, TaskScheduler.Default);
            }

            var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            infoStack.Children.Add(new TextBlock
            {
                Text = Path.GetFileName(path),
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            infoStack.Children.Add(new TextBlock
            {
                Text = fileInfo.Exists ? FormatBytes(fileInfo.Length) : string.Empty,
                Opacity = 0.65,
                FontSize = 11.5,
            });
            Grid.SetColumn(infoStack, 2);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
            };
            var upBtn = new Button
            {
                Content = "↑",
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 3, 0),
                IsEnabled = index > 0,
            };
            upBtn.Click += (_, _) => MoveReorderItem(index, index - 1);

            var downBtn = new Button
            {
                Content = "↓",
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 3, 0),
                IsEnabled = index < _inputPaths.Count - 1,
            };
            downBtn.Click += (_, _) => MoveReorderItem(index, index + 1);

            var removeBtn = new Button
            {
                Content = "×",
                Padding = new Thickness(6, 2, 6, 2),
                IsEnabled = _inputPaths.Count > 1,
            };
            removeBtn.Click += (_, _) =>
            {
                _inputPaths.RemoveAt(index);
                RebuildReorderList();
                RefreshOptionVisibility();
                RefreshDefaultOutputPathIfAuto();
                SchedulePreviewRefresh(immediate: true);
            };

            actions.Children.Add(upBtn);
            actions.Children.Add(downBtn);
            actions.Children.Add(removeBtn);
            Grid.SetColumn(actions, 3);

            rowGrid.Children.Add(handle);
            rowGrid.Children.Add(thumbBorder);
            rowGrid.Children.Add(infoStack);
            rowGrid.Children.Add(actions);

            var transform = new TranslateTransform();
            var rowBorder = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromArgb(16, 128, 128, 128)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 0, 0, 5),
                RenderTransform = transform,
                Cursor = Cursors.SizeAll,
                Child = rowGrid,
            };

            rowBorder.MouseLeftButtonDown += (_, e) =>
            {
                if (IsInsideButton(e.OriginalSource as DependencyObject))
                {
                    return;
                }

                _dragStartPoint = e.GetPosition(_reorderListPanel);
                _draggingIndex = _reorderListPanel.Children.IndexOf(rowBorder);
                _isDraggingRow = false;
                rowBorder.CaptureMouse();
                e.Handled = true;
            };

            rowBorder.MouseMove += (_, e) =>
            {
                if (_draggingIndex < 0 || !rowBorder.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
                {
                    return;
                }

                var pos = e.GetPosition(_reorderListPanel);
                var dy = pos.Y - _dragStartPoint.Y;

                if (!_isDraggingRow && Math.Abs(dy) > SystemParameters.MinimumVerticalDragDistance)
                {
                    _isDraggingRow = true;
                    Panel.SetZIndex(rowBorder, 10);
                    rowBorder.Opacity = 0.92;
                    rowBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 124, 65));
                }

                if (!_isDraggingRow)
                {
                    return;
                }

                transform.BeginAnimation(TranslateTransform.YProperty, null);
                transform.Y = dy;

                var stepHeight = rowBorder.ActualHeight + 5;
                if (stepHeight <= 10)
                {
                    return;
                }

                if (dy > stepHeight * 0.55 && _draggingIndex < _inputPaths.Count - 1)
                {
                    SwapRowsLive(_draggingIndex, _draggingIndex + 1, -stepHeight);
                    _draggingIndex++;
                    _dragStartPoint.Y += stepHeight;
                    transform.Y = pos.Y - _dragStartPoint.Y;
                }
                else if (dy < -stepHeight * 0.55 && _draggingIndex > 0)
                {
                    SwapRowsLive(_draggingIndex, _draggingIndex - 1, stepHeight);
                    _draggingIndex--;
                    _dragStartPoint.Y -= stepHeight;
                    transform.Y = pos.Y - _dragStartPoint.Y;
                }
            };

            void FinishDrag()
            {
                if (rowBorder.IsMouseCaptured)
                {
                    rowBorder.ReleaseMouseCapture();
                }

                if (_draggingIndex < 0)
                {
                    return;
                }

                var wasDragging = _isDraggingRow;
                _draggingIndex = -1;
                _isDraggingRow = false;

                Panel.SetZIndex(rowBorder, 0);
                rowBorder.Opacity = 1.0;
                rowBorder.BorderBrush = Brushes.Transparent;

                if (wasDragging)
                {
                    var snap = new DoubleAnimation(transform.Y, 0, TimeSpan.FromMilliseconds(140))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    };
                    snap.Completed += (_, _) =>
                    {
                        _saveButton.Content = "Save";
                        RebuildReorderList();
                        RefreshDefaultOutputPathIfAuto();
                        SchedulePreviewRefresh(immediate: true);
                    };
                    transform.BeginAnimation(TranslateTransform.YProperty, snap);
                }
            }

            rowBorder.MouseLeftButtonUp += (_, _) => FinishDrag();
            rowBorder.LostMouseCapture += (_, _) => FinishDrag();

            _reorderListPanel.Children.Add(rowBorder);
        }
    }

    private void SwapRowsLive(int fromIndex, int toIndex, double siblingSlideFrom)
    {
        if (_reorderListPanel is null)
        {
            return;
        }

        var path = _inputPaths[fromIndex];
        _inputPaths.RemoveAt(fromIndex);
        _inputPaths.Insert(toIndex, path);

        var draggedEl = _reorderListPanel.Children[fromIndex];
        _reorderListPanel.Children.RemoveAt(fromIndex);
        _reorderListPanel.Children.Insert(toIndex, draggedEl);

        if (_reorderListPanel.Children[fromIndex] is FrameworkElement displaced
            && displaced.RenderTransform is TranslateTransform siblingTransform)
        {
            var slide = new DoubleAnimation(siblingSlideFrom, 0, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            siblingTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        }
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Button)
            {
                return true;
            }
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private void MoveReorderItem(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= _inputPaths.Count || toIndex < 0 || toIndex >= _inputPaths.Count)
        {
            return;
        }

        var item = _inputPaths[fromIndex];
        _inputPaths.RemoveAt(fromIndex);
        _inputPaths.Insert(toIndex, item);
        _saveButton.Content = "Save";
        RebuildReorderList();
        RefreshDefaultOutputPathIfAuto();
        SchedulePreviewRefresh(immediate: true);
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.##} {units[unit]}";
    }
}
