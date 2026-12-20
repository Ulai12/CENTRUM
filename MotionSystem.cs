using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace Centrum;

/// <summary>
/// Animations de navigation légères, exécutées par Windows Composition.
/// </summary>
internal static class MotionSystem
{
    internal static void PlayPageTransition(UIElement element, bool enabled)
    {
        if (!enabled)
        {
            var immediateVisual = ElementCompositionPreview.GetElementVisual(element);
            immediateVisual.StopAnimation("Opacity");
            immediateVisual.StopAnimation("Offset");
            immediateVisual.Opacity = 1f;
            immediateVisual.Offset = Vector3.Zero;
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        Compositor compositor = visual.Compositor;

        visual.StopAnimation("Opacity");
        visual.StopAnimation("Offset");
        visual.Opacity = 0f;
        visual.Offset = new Vector3(0f, 9f, 0f);

        ScalarKeyFrameAnimation opacity = compositor.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(1f, 1f);
        opacity.Duration = TimeSpan.FromMilliseconds(190);

        Vector3KeyFrameAnimation offset = compositor.CreateVector3KeyFrameAnimation();
        offset.InsertKeyFrame(1f, Vector3.Zero);
        offset.Duration = TimeSpan.FromMilliseconds(230);

        visual.StartAnimation("Opacity", opacity);
        visual.StartAnimation("Offset", offset);
    }
}
