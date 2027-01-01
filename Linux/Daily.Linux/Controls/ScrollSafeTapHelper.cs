using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Daily.Linux.Controls;

/// <summary>
/// Distinguishes intentional taps/clicks from touch or trackpad swipe scrolling inside ScrollViewers.
/// Never marks PointerPressed as handled so Avalonia's ScrollGestureRecognizer receives drag gestures uninterrupted.
/// </summary>
public static class ScrollSafeTapHelper
{
    private const double ScrollOffsetToleranceDip = 3.0;
    private const double ReleaseBoundsSlopDip = 8.0;

    public static void Attach(
        Control target,
        Action onTap,
        ScrollViewer? scrollViewer = null,
        double dragThresholdDip = 10.0,
        Func<bool>? canTap = null)
    {
        bool armed = false;
        int armedPointerId = -1;
        Point pressPoint = default;
        Vector pressOffset = default;
        ScrollViewer? activeScroller = null;
        double thresholdSq = dragThresholdDip * dragThresholdDip;

        Visual GetReferenceVisual() => (Visual?)activeScroller ?? TopLevel.GetTopLevel(target) ?? target;

        bool ExceededScrollOrDrag(PointerEventArgs e)
        {
            var cur = e.GetPosition(GetReferenceVisual());
            double dx = cur.X - pressPoint.X;
            double dy = cur.Y - pressPoint.Y;
            if ((dx * dx + dy * dy) > thresholdSq)
                return true;

            if (activeScroller != null)
            {
                var off = activeScroller.Offset;
                if (Math.Abs(off.X - pressOffset.X) > ScrollOffsetToleranceDip
                    || Math.Abs(off.Y - pressOffset.Y) > ScrollOffsetToleranceDip)
                    return true;
            }
            return false;
        }

        target.PointerPressed += (_, e) =>
        {
            if (e.Handled || (canTap != null && !canTap()))
                return;

            var pt = e.GetCurrentPoint(target);
            bool isPrimary = pt.Properties.IsLeftButtonPressed
                || e.Pointer.Type is PointerType.Touch or PointerType.Pen;
            if (!isPrimary)
                return;

            if (IsInteractiveDescendant(e.Source as Visual, target))
                return;

            activeScroller = scrollViewer ?? target.FindAncestorOfType<ScrollViewer>();
            pressPoint = e.GetPosition(GetReferenceVisual());
            pressOffset = activeScroller?.Offset ?? default;
            armedPointerId = e.Pointer.Id;
            armed = true;
        };

        target.PointerMoved += (_, e) =>
        {
            if (!armed || e.Pointer.Id != armedPointerId)
                return;

            if (ExceededScrollOrDrag(e))
                armed = false;
        };

        target.PointerCaptureLost += (_, _) => armed = false;

        target.PointerReleased += (_, e) =>
        {
            if (!armed || e.Pointer.Id != armedPointerId)
                return;

            armed = false;

            if (e.Handled || (canTap != null && !canTap()))
                return;

            if (IsInteractiveDescendant(e.Source as Visual, target))
                return;

            if (ExceededScrollOrDrag(e))
                return;

            var local = e.GetPosition(target);
            var bounds = target.Bounds;
            if (local.X < -ReleaseBoundsSlopDip || local.X > bounds.Width + ReleaseBoundsSlopDip
                || local.Y < -ReleaseBoundsSlopDip || local.Y > bounds.Height + ReleaseBoundsSlopDip)
                return;

            e.Handled = true;
            onTap();
        };
    }

    private static bool IsInteractiveDescendant(Visual? source, Visual stopAt)
    {
        Visual? cur = source;
        while (cur != null && !ReferenceEquals(cur, stopAt))
        {
            if (cur is Button or ToggleButton or TextBox or ComboBox or CheckBox or Slider or ScrollBar)
                return true;
            cur = cur.GetVisualParent();
        }
        return false;
    }
}
