using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GameTierList.Core;
using GameTierList.Desktop.Controls;

namespace GameTierList.Desktop;

// Keep the gesture inside this control. No OS data object, clipboard or
// cross-window payload, and losing capture never commits a move.
public partial class BoardView
{
    private Button? pressed;
    private Point start;
    private bool dragging;
    private Canvas? activeIndicator;
    private DispatcherTimer? scrollTimer;

    private void StartPointer(object sender, MouseButtonEventArgs e)
    {
        if (!CanMove || sender is not Button { Content: BoardCard card } button) return;
        e.Handled = true;
        button.Focus();
        Select(card.GameId);
        start = e.GetPosition(Surface);
        if (Surface.CaptureMouse()) pressed = button;
    }

    private void PointerMoved(object sender, MouseEventArgs e)
    {
        if (pressed == null) return;
        if (e.LeftButton != MouseButtonState.Pressed || !CanMove) { StopPointer(); return; }
        var point = e.GetPosition(Surface);
        if (!dragging)
        {
            if (Math.Abs(point.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(point.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            dragging = true;
            pressed.Opacity = .5;
            Surface.ForceCursor = true;
            scrollTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(45), DispatcherPriority.Input, ScrollTick, Dispatcher);
        }
        ShowDrop(point);
    }

    private void ScrollTick(object? sender, EventArgs e)
    {
        if (!dragging || !CanMove || !Surface.IsMouseCaptured) { StopPointer(); return; }
        var point = Mouse.GetPosition(RowsScroll);
        if (!new Rect(RowsScroll.RenderSize).Contains(point)) return;
        var dy = point.Y < 24 ? -14 : point.Y > RowsScroll.ActualHeight - 24 ? 14 : 0;
        if (dy == 0) return;
        RowsScroll.ScrollToVerticalOffset(RowsScroll.VerticalOffset + dy);
        RowsScroll.UpdateLayout();
        ShowDrop(Mouse.GetPosition(Surface));
    }

    private void ResetIndicator()
    {
        activeIndicator?.Children.Clear();
        activeIndicator = null;
        Tray.SetResourceReference(Border.BorderBrushProperty, "Line");
    }

    internal (Guid? Tier, int Gap)? ShowDrop(Point point)
    {
        ResetIndicator();
        if (!CanMove || !new Rect(Surface.RenderSize).Contains(point)) return null;
        if (new Rect(Tray.RenderSize).Contains(Surface.TranslatePoint(point, Tray)))
        {
            Tray.SetResourceReference(Border.BorderBrushProperty, "Accent");
            Surface.Cursor = Cursors.Hand;
            return (null, 0);
        }
        if (new Rect(0, 0, RowsScroll.ViewportWidth, RowsScroll.ViewportHeight).Contains(Surface.TranslatePoint(point, RowsScroll)))
        {
            foreach (var (key, lane) in rows)
            {
                if (!new Rect(lane.Row.RenderSize).Contains(Surface.TranslatePoint(point, lane.Row))) continue;
                var panel = lane.Panel;
                var position = Surface.TranslatePoint(point, panel);
                var bounds = panel.Children.Cast<Button>().Select(tile =>
                    new Rect(tile.TranslatePoint(default, panel), tile.RenderSize)).ToList();
                int index = position.X < 0 ? bounds.Count : BoardDropCalculator.ComputeIndex(bounds, position);
                var (x, top, bottom) = BoardDropCalculator.ComputeCaret(bounds, index, lane.Indicator.ActualHeight);
                activeIndicator = lane.Indicator;
                var caret = new Border { Width = 3, Height = Math.Max(1, bottom - top), CornerRadius = new CornerRadius(1) };
                caret.SetResourceReference(BackgroundProperty, "Accent");
                Canvas.SetLeft(caret, Math.Min(x, Math.Max(0, activeIndicator.ActualWidth - 3)));
                Canvas.SetTop(caret, bounds.Count == 0 ? 8 : panel.TranslatePoint(new Point(x, top), activeIndicator).Y);
                activeIndicator.Children.Add(caret);
                Surface.Cursor = Cursors.Hand;
                return (key, index);
            }
        }
        Surface.Cursor = Cursors.No;
        return null;
    }

    private void PointerReleased(object sender, MouseButtonEventArgs e)
    {
        if (pressed == null) return;
        e.Handled = true;
        if (dragging) CommitDrop(e.GetPosition(Surface));
        else StopPointer();
    }

    internal void CommitDrop(Point point)
    {
        var target = ShowDrop(point);
        StopPointer();
        if (target is { } drop) Place(drop.Tier, drop.Gap);
    }

    private void StopPointer()
    {
        if (pressed != null) pressed.Opacity = 1;
        pressed = null;
        dragging = false;
        scrollTimer?.Stop();
        scrollTimer = null;
        Surface.ForceCursor = false;
        Surface.Cursor = null;
        ResetIndicator();
        if (Surface.IsMouseCaptured) Surface.ReleaseMouseCapture();
    }

    private void LostPointer(object sender, MouseEventArgs e)
    {
        if (pressed != null && !Surface.IsMouseCaptured) StopPointer();
    }

    private void SurfaceEnabled(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!Surface.IsEnabled && pressed != null) StopPointer();
    }
}
