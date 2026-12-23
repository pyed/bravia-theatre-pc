using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BraviaTheatre.UI.Controls;

namespace BraviaTheatre.Tests;

public class LevelSliderTests(WpfApplicationFixture wpf)
{
    [Theory]
    [InlineData(0, 100)]
    [InlineData(-10, 10)]
    public void ThumbSitsUnderThePointThatSetsItsValue(double minimum, double maximum)
    {
        const double width = 220;
        for (var value = minimum; value <= maximum; value++)
        {
            var x = LevelSlider.PositionOf(value, width, minimum, maximum);
            Assert.Equal(value, LevelSlider.ValueAt(x, width, minimum, maximum), precision: 6);
        }
    }

    [Fact]
    public void PointsBeyondTheEndsGiveTheEnds()
    {
        Assert.Equal(0, LevelSlider.ValueAt(-40, 220, 0, 100));
        Assert.Equal(100, LevelSlider.ValueAt(400, 220, 0, 100));
        // Before its first layout a slider has no width.
        Assert.Equal(0, LevelSlider.ValueAt(5, 0, 0, 100));
    }

    [Fact]
    public void EndKeyDoesNotJumpToFullVolume() => wpf.Run(() =>
    {
        var volume = new LevelSlider { Maximum = 100, Value = 20, IgnoresEndKey = true };
        Slider.MaximizeValue.Execute(null, volume);
        Assert.Equal(20, volume.Value);

        var other = new LevelSlider { Maximum = 100, Value = 20 };
        Slider.MaximizeValue.Execute(null, other);
        Assert.Equal(100, other.Value);
    });

    [Fact]
    public void FirstPressTakesHoldOfTheSlider() => wpf.Run(() =>
    {
        // Slider marks the press that gives it the focus as handled, so the first drag did nothing.
        var slider = new LevelSlider { Maximum = 100, Width = 200, Height = 32 };
        var window = new Window { Content = slider };
        try
        {
            WpfApplicationFixture.ShowOutOfSight(window);
            Assert.False(slider.IsFocused);

            foreach (var routedEvent in new[] { Mouse.PreviewMouseDownEvent, Mouse.MouseDownEvent })
                slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routedEvent });

            Assert.True(slider.IsDragging);
            Assert.True(slider.IsFocused);
            slider.ReleaseMouseCapture();
            Assert.False(slider.IsDragging);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void LostDragIsReportedOnce() => wpf.Run(() =>
    {
        // The flyout hides in the middle of a drag when another window takes the focus.
        var slider = new LevelSlider { Maximum = 100 };
        var ended = 0;
        slider.DragEnded += (_, _) => ended++;

        slider.BeginDrag();
        Assert.True(slider.IsDragging);
        LoseCapture();
        LoseCapture();

        Assert.False(slider.IsDragging);
        Assert.Equal(1, ended);

        void LoseCapture() => slider.RaiseEvent(
            new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.LostMouseCaptureEvent });
    });
}
