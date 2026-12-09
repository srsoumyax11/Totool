using System;
using System.Collections.Generic;

namespace Totool.Core.Abstractions;

public enum ToolOptionKind
{
    Slider,
    Dropdown,
    Segmented,
    Toggle,
    Text,
    Password,
    Info,
    ActionSequence,
}

/// <summary>
/// Declarative descriptor for a single tool setting so UI surfaces can render controls dynamically.
/// </summary>
public sealed record ToolOptionDescriptor
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public required ToolOptionKind Kind { get; init; }
    public object? DefaultValue { get; init; }
    public double Min { get; init; }
    public double Max { get; init; } = 100;
    public double Step { get; init; } = 1;
    public IReadOnlyList<string>? Choices { get; init; }
    public string? Description { get; init; }

    /// <summary>Optional group key to place adjacent options side-by-side in a row.</summary>
    public string? GroupKey { get; init; }

    /// <summary>Optional predicate evaluated against current option values to show or hide this control.</summary>
    public Func<IReadOnlyDictionary<string, object?>, bool>? VisibleWhen { get; init; }

    /// <summary>Optional dropdown ID to sync two-way with a slider.</summary>
    public string? SyncWithDropdownId { get; init; }

    /// <summary>Maps dropdown choice names to slider values for two-way sync.</summary>
    public IReadOnlyDictionary<string, int>? PresetValues { get; init; }

    /// <summary>Dropdown choice selected automatically when the user drags the slider manually.</summary>
    public string? CustomChoiceName { get; init; }

    /// <summary>When true on a Slider, displays industry-standard Red/Amber/Green quality zones.</summary>
    public bool ShowQualityZones { get; init; }
}
