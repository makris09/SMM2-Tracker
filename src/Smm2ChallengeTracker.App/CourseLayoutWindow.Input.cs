using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App;

internal sealed partial class CourseLayoutWindow
{
    private sealed record Gesture(CourseOverlayElement Item, Rect Start, Point Origin, (int X, int Y) Edge);

    private Gesture? _gesture;
    private Point? _layerOrigin;
    private int? _dropIndex;

    private void HandleShortcut(object sender, KeyEventArgs e)
    {
        if (PresetLayer.IsVisible)
        {
            if (e.Key == Key.Escape)
            {
                ClosePresets();
                PresetButton.Focus();
                e.Handled = true;
            }
            return;
        }
        if (e.Key == Key.Escape && _compact && TilePanel.IsVisible)
        {
            ShowTiles(false);
            OpenTiles.Focus();
            e.Handled = true;
            return;
        }
        // Text edits and drop-down navigation must keep their native keyboard behavior.
        if (e.OriginalSource is TextBox || Keyboard.FocusedElement is TextBox ||
            FontChoice.IsDropDownOpen || _gesture != null || _layerOrigin != null) return;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z && UndoEdit.IsEnabled)
        {
            TryEdit(Undo);
            e.Handled = true;
            return;
        }
        if (FontChoice.IsKeyboardFocusWithin || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
        if (e.Key == Key.Delete && Selection != null)
        {
            e.Handled = true;
            if (!e.IsRepeat) TryEdit(RemoveSelected);
            return;
        }
        if (Keyboard.FocusedElement is RadioButton) return;
        if (Selection != null && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            if (Layers.IsKeyboardFocusWithin && e.Key is Key.Up or Key.Down) return;
            e.Handled = true;
            TryEdit(() => Nudge(e.Key, Keyboard.Modifiers == ModifierKeys.Shift));
        }
    }

    internal void Nudge(Key key, bool largeStep)
    {
        CommitInputs();
        if (Selection is not { } item) return;
        var step = largeStep ? 10 : 1;
        var dx = key switch { Key.Left => -step, Key.Right => step, _ => 0 };
        var dy = key switch { Key.Up => -step, Key.Down => step, _ => 0 };
        Position(item, item.X + dx, item.Y + dy);
    }

    private void Position(CourseOverlayElement item, double x, double y)
    {
        x = Math.Clamp(x, 0, Surface.Width - item.Width);
        y = Math.Clamp(y, 0, Surface.Height - item.Height);
        if (item.X == x && item.Y == y) return;
        item.X = x;
        item.Y = y;
        var border = Surface.Children.OfType<Border>().First(b => (string)b.Tag == item.Id);
        Canvas.SetLeft(border, x);
        Canvas.SetTop(border, y);
        FillFields();
        UpdateStatus();
    }

    private (int X, int Y) Edge(Border box, Point p)
    {
        var scale = Math.Min(Workspace.ActualWidth / Surface.Width, Workspace.ActualHeight / Surface.Height);
        var grab = 6 / Math.Max(.01, scale);
        int Side(double v, double extent)
        {
            var width = Math.Min(grab, extent / 4);
            if (v < width) return -1;
            return v > extent - width ? 1 : 0;
        }
        return (Side(p.X, box.ActualWidth), Side(p.Y, box.ActualHeight));
    }

    private void AttachPointer(LayerBox box, CourseOverlayElement item)
    {
        box.MouseEnter += (_, _) => box.InvalidateVisual();
        box.MouseLeave += (_, _) => box.InvalidateVisual();
        box.MouseMove += (_, e) =>
        {
            var edge = Edge(box, e.GetPosition(box));
            box.Cursor = edge switch
            {
                (0, 0) => Cursors.SizeAll,
                (0, _) => Cursors.SizeNS,
                (_, 0) => Cursors.SizeWE,
                _ when edge.X == edge.Y => Cursors.SizeNWSE,
                _ => Cursors.SizeNESW
            };
        };
        box.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            var edge = Edge(box, e.GetPosition(box));
            if (!SelectElement(item.Id)) return;
            Surface.Focus();
            if (!Surface.CaptureMouse()) return;
            var bounds = new Rect(item.X, item.Y, item.Width, item.Height);
            _gesture = new Gesture(item, bounds, e.GetPosition(Surface), edge);
        };
    }

    private void BindCanvas()
    {
        Surface.MouseMove += (_, e) =>
        {
            if (_gesture is not { } drag || !Surface.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            var delta = e.GetPosition(Surface) - drag.Origin;
            var dx = Math.Round(delta.X);
            var dy = Math.Round(delta.Y);
            var rect = drag.Start;
            if (drag.Edge == (0, 0))
            {
                Position(drag.Item, rect.X + dx, rect.Y + dy);
                return;
            }
            var left = drag.Edge.X < 0 ? Math.Clamp(rect.Left + dx, 0, rect.Right - 16) : rect.Left;
            var top = drag.Edge.Y < 0 ? Math.Clamp(rect.Top + dy, 0, rect.Bottom - 16) : rect.Top;
            var right = drag.Edge.X > 0 ? Math.Clamp(rect.Right + dx, left + 16, Surface.Width) : rect.Right;
            var bottom = drag.Edge.Y > 0 ? Math.Clamp(rect.Bottom + dy, top + 16, Surface.Height) : rect.Bottom;
            var item = drag.Item;
            if (left == item.X && top == item.Y && right == item.X + item.Width && bottom == item.Y + item.Height) return;
            item.AutoSize = false;
            item.X = left;
            item.Y = top;
            item.Width = right - left;
            item.Height = bottom - top;
            Render();
        };
        Surface.MouseLeftButtonUp += (_, e) =>
        {
            if (!Surface.IsMouseCaptured) return;
            Surface.ReleaseMouseCapture();
            e.Handled = true;
        };
        Surface.LostMouseCapture += (_, _) =>
        {
            if (_gesture == null) return;
            _gesture = null;
            UpdateStatus();
        };
    }

    private void BindLayerList()
    {
        Layers.SelectionChanged += (_, _) =>
        {
            if (!_selecting && Layers.SelectedItem is ListBoxItem row)
                SelectElement((string)row.Tag);
        };
        Layers.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(Layers, e.OriginalSource as DependencyObject) is not ListBoxItem row)
                return;
            e.Handled = true;
            if (!SelectElement((string)row.Tag)) return;
            Surface.Focus();
            if (Layers.CaptureMouse()) _layerOrigin = e.GetPosition(Layers);
        };
        Layers.MouseMove += (_, e) =>
        {
            if (!_layerOrigin.HasValue || e.LeftButton != MouseButtonState.Pressed) return;
            var point = e.GetPosition(Layers);
            if (Math.Abs(point.Y - _layerOrigin.Value.Y) < SystemParameters.MinimumVerticalDragDistance &&
                !_dropIndex.HasValue) return;
            ShowDropLocation(point);
        };
        Layers.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_layerOrigin.HasValue) return;
            var insertion = _dropIndex;
            Layers.ReleaseMouseCapture();
            if (insertion.HasValue) TryEdit(() => DropLayer(insertion.Value));
            e.Handled = true;
        };
        Layers.LostMouseCapture += (_, _) =>
        {
            _layerOrigin = null;
            _dropIndex = null;
            DropIndicator.Visibility = Visibility.Collapsed;
        };
    }

    private void ShowDropLocation(Point point)
    {
        if (point.X < 0 || point.X > Layers.ActualWidth || point.Y < 0 || point.Y > Layers.ActualHeight)
        {
            _dropIndex = null;
            DropIndicator.Visibility = Visibility.Collapsed;
            return;
        }
        double line = 0;
        int index = 0;
        foreach (ListBoxItem row in Layers.Items)
        {
            var y = row.TranslatePoint(new Point(), Layers).Y;
            line = y;
            if (point.Y < y + row.ActualHeight / 2) break;
            line += row.ActualHeight;
            index++;
        }
        _dropIndex = index;
        DropIndicator.Visibility = Visibility.Visible;
        DropIndicator.Margin = new Thickness(4, Math.Clamp(line - 1, 0, Math.Max(0, Layers.ActualHeight - 2)), 4, 0);
        if (point.Y < 12 && index > 0) Layers.ScrollIntoView(Layers.Items[index - 1]);
        if (point.Y > Layers.ActualHeight - 12 && index < Layers.Items.Count) Layers.ScrollIntoView(Layers.Items[index]);
    }

    // Insertion slots run top to bottom. The saved list runs in the opposite direction.
    internal void DropLayer(int slot)
    {
        int current = Elements.FindIndex(item => item.Id == _selected);
        if (current < 0 || slot < 0 || slot > Elements.Count) return;
        int target = Elements.Count - slot;
        if (current < target) target--;
        MoveSelected(target - current);
    }

    private void MoveSelected(int offset)
    {
        CommitInputs();
        int index = Elements.FindIndex(item => item.Id == _selected);
        int target = index + offset;
        if (offset == 0 || index < 0 || target < 0 || target >= Elements.Count) return;
        var item = Elements[index];
        Elements.RemoveAt(index);
        Elements.Insert(target, item);
        Render();
    }
}
