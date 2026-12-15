using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace EtwprofGui.Views;

internal static class LayoutAnimations
{
    // Expander only animates its own content; the elements below it would jump to their new position. This makes them
    // glide there instead (matching Expander's animation). Call after the first layout (e.g. in Loaded), so loading
    // doesn't animate.
    public static void AnimateMoves(params Panel[] panels)
    {
        foreach (var panel in panels)
        {
            var compositor = ElementCompositionPreview.GetElementVisual(panel).Compositor;
            var offset = compositor.CreateVector3KeyFrameAnimation();
            offset.Target = "Offset";
            offset.InsertExpressionKeyFrame(1f, "this.FinalValue",
                                            compositor.CreateCubicBezierEasingFunction(new(0f, 0f), new(0f, 1f)));
            offset.Duration = TimeSpan.FromMilliseconds(333);
            var animations = compositor.CreateImplicitAnimationCollection();
            animations["Offset"] = offset;
            foreach (var child in panel.Children)
                ElementCompositionPreview.GetElementVisual(child).ImplicitAnimations = animations;
        }
    }

    // Expander starts its expand animation from -ContentHeight, but only learns that height from the content's
    // SizeChanged. On the first expand the content hasn't been measured yet, so the first frame shows it fully open, then
    // it snaps closed and animates. A synchronous layout pass right after the expand starts provides the height in time.
    public static void FixFirstExpand(Expander expander)
    {
        long token = 0;
        token = expander.RegisterPropertyChangedCallback(Expander.IsExpandedProperty, (_, _) =>
        {
            if (!expander.IsExpanded)
                return;
            expander.UpdateLayout();
            expander.UnregisterPropertyChangedCallback(Expander.IsExpandedProperty, token);
        });
    }
}
