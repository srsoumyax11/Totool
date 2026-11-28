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
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Totool.Core.Abstractions;

namespace Totool.UI;

/// <summary>
/// Compact, Fluent-themed settings-and-save dialog dynamically generated from an <see cref="ITool"/>'s
/// <see cref="ToolOptionDescriptor"/> metadata.
/// </summary>
internal sealed class ToolDialogWindow : Window
{
    private readonly ITool _tool;
    private readonly IReadOnlyList<string> _inputPaths;
    private readonly string _inputPath;
    private readonly bool _isBatchFolderMode;
    private readonly bool _isBatchCombinedFileMode;
    private readonly Dictionary<string, Func<object?>> _optionReaders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ComboBox> _dropdownControls = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<(ToolOptionDescriptor Option, Slider Slider)>> _linkedSliders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(ToolOptionDescriptor Option, FrameworkElement Element)> _optionControls = [];
    private TextBlock? _rightEstimateText;
    private readonly TextBox _outputPathBox;
    private readonly CheckBox _overwriteBox;
    private readonly ProgressBar _progressBar;
    private readonly TextBlock _statusText;
    private readonly Button _saveButton;
    private readonly Button _cancelButton;
    private readonly Button _openFolderButton;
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
        _inputPaths = inputPaths;
        _inputPath = inputPaths[0];
        _isBatchFolderMode = inputPaths.Count > 1 && tool is IBatchTool { CombinesToSingleFile: false };
        _isBatchCombinedFileMode = inputPaths.Count > 1 && tool is IBatchTool { CombinesToSingleFile: true };

        Title = $"Totool — {tool.Category} › {tool.Name}";
        Width = 460;
        SizeToContent = SizeToContent.Height;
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
            Text = _isBatchFolderMode ? "Save to Folder" : "Save As",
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

        _overwriteBox = new CheckBox
        {
            Content = _isBatchFolderMode ? "Overwrite original files" : "Overwrite original file",
            Margin = new Thickness(0, 2, 0, 12),
            Visibility = _isBatchCombinedFileMode ? Visibility.Collapsed : Visibility.Visible,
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

        // Progress & status
        _progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            Height = 4,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8),
        };
        root.Children.Add(_progressBar);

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

        footer.Children.Add(_openFolderButton);
        footer.Children.Add(_cancelButton);
        footer.Children.Add(_saveButton);
        root.Children.Add(footer);

        Content = root;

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
                var initial = option.DefaultValue is int i ? i : (int)option.Min;
                var valueText = new TextBlock
                {
                    Text = initial.ToString(CultureInfo.InvariantCulture),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Opacity = 0.8,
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
                    Value = initial,
                };
                slider.ValueChanged += (_, e) =>
                {
                    valueText.Text = ((int)Math.Round(e.NewValue)).ToString(CultureInfo.InvariantCulture);
                    if (!_isSyncingPreset
                        && !string.IsNullOrEmpty(option.SyncWithDropdownId)
                        && !string.IsNullOrEmpty(option.CustomChoiceName)
                        && _dropdownControls.TryGetValue(option.SyncWithDropdownId, out var linkedCombo))
                    {
                        _isSyncingPreset = true;
                        linkedCombo.SelectedItem = option.CustomChoiceName;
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
                _optionReaders[option.Id] = () => (int)Math.Round(slider.Value);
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
                    SelectedItem = option.DefaultValue?.ToString(),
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
                    IsChecked = option.DefaultValue is bool b && b,
                };
                check.Checked += (_, _) => OnOptionChanged();
                check.Unchecked += (_, _) => OnOptionChanged();
                container.Children.Add(check);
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

            case ToolOptionKind.Text:
            default:
            {
                container.Children.Add(new TextBlock
                {
                    Text = option.Label,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(0, 0, 0, 4),
                });
                var box = new TextBox { Text = option.DefaultValue?.ToString() ?? string.Empty };
                box.TextChanged += (_, _) => OnOptionChanged();
                container.Children.Add(box);
                _optionReaders[option.Id] = () => box.Text;
                break;
            }
        }

        return container;
    }

    private void OnOptionChanged()
    {
        RefreshOptionVisibility();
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
        return dict;
    }

    private void OnBrowseClicked(object sender, RoutedEventArgs e)
    {
        var current = _outputPathBox.Text;
        if (_isBatchFolderMode)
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
        _progressBar.Visibility = Visibility.Visible;
        _progressBar.Value = 0.05;
        _openFolderButton.Visibility = Visibility.Collapsed;
        ShowStatus("Processing...", isError: false);

        _cts = new CancellationTokenSource();
        var options = ReadCurrentOptions();
        options["__overwrite"] = _overwriteBox.IsChecked == true;
        var progress = new Progress<double>(p => _progressBar.Value = Math.Clamp(p, 0, 1));

        try
        {
            var result = await Task.Run(
                () => _inputPaths.Count > 1 && _tool is IBatchTool batchTool
                    ? batchTool.ExecuteBatchAsync(_inputPaths, outputPath, options, progress, _cts.Token)
                    : _tool.ExecuteAsync(_inputPath, outputPath, options, progress, _cts.Token),
                _cts.Token);

            if (result.Success && result.OutputPath is not null)
            {
                _lastSavedPath = result.OutputPath;
                _progressBar.Value = 1;
                var delta = result.SavedPercent >= 0
                    ? $"{result.SavedPercent:F1}% smaller"
                    : $"{Math.Abs(result.SavedPercent):F1}% larger";
                ShowStatus($"Saved: {FormatBytes(result.OriginalBytes)} → {FormatBytes(result.OutputBytes)} ({delta})", isError: false, isSuccess: true);
                _openFolderButton.Visibility = Visibility.Visible;
                _cancelButton.Content = "Close";
                RefreshDefaultOutputPathIfAuto();
            }
            else
            {
                ShowStatus(result.ErrorMessage ?? "Operation failed.", isError: true);
            }
        }
        catch (OperationCanceledException)
        {
            ShowStatus("Cancelled.", isError: false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, isError: true);
        }
        finally
        {
            _saveButton.IsEnabled = true;
        }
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
                () => previewTool.GeneratePreviewAsync(_inputPath, options, cts.Token),
                cts.Token);

            if (cts.IsCancellationRequested || result is null)
            {
                return;
            }

            UpdateOutputSummaryNameOnly(result.SummaryText);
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
        catch
        {
            UpdateOutputSummaryNameOnly();
        }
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
