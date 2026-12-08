// The TrickTracker entry's look: label alignment, size and margins, the panel image colour, and the overlay's rect.
using System;
using System.Linq;
using System.Text;
using SplitProbe;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        GameObject tracker = null;
        foreach (var t in UnityEngine.Object.FindObjectsOfType<RectTransform>(true)) if (t.name == "TrickTracker") { tracker = t.gameObject; break; }
        if (tracker == null) { o.AppendLine("no tracker"); return; }
        var label = tracker.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault();
        if (label != null) o.AppendLine($"label align {label.alignment} size {label.fontSize} auto {label.enableAutoSizing} margin {label.margin} color {label.color} wrap {label.enableWordWrapping}");
        var img = tracker.GetComponentsInChildren<Image>(true).FirstOrDefault();
        if (img != null) o.AppendLine($"panel image {img.color} sprite {(img.sprite != null ? img.sprite.name : "-")} enabled {img.enabled}");
        var layout = tracker.GetComponentsInChildren<VerticalLayoutGroup>(true).FirstOrDefault();
        if (layout != null) o.AppendLine($"layout align {layout.childAlignment} spacing {layout.spacing} pad {layout.padding.left},{layout.padding.right},{layout.padding.top},{layout.padding.bottom} ctrl {layout.childControlWidth}/{layout.childControlHeight} expand {layout.childForceExpandWidth}");
        var parent = tracker.transform.parent.Cast<RectTransform>();
        o.AppendLine($"parent {parent.name} rect {parent.rect} anchors {parent.anchorMin}-{parent.anchorMax}");
        var canvas = tracker.GetComponentInParent<Canvas>();
        o.AppendLine($"canvas {canvas.name} scale {canvas.scaleFactor} rect {canvas.GetComponent<RectTransform>().rect}");
    }
}
