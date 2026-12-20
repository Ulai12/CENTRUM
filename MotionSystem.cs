using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace Centrum;

/// <summary>
/// Transitions de navigation discrètes, exécutées par Windows Composition.
/// </summary>
internal static class MotionSystem
{
    internal static void PlayPageTransition(UIElement element, bool enabled)
    {
        Visual visual = ElementCompositionPreview.GetElementVisual(element);
        visual.StopAnimation("Opacity");
        visual.StopAnimation("Offset");

        if (!enabled)
        {
            visual.Opacity = 1f;
            visual.Offset = Vector3.Zero;
            return;
        }

        Compositor compositor = visual.Compositor;
        visual.Opacity = 0.96f;
        visual.Offset = new Vector3(0f, 6f, 0f);

        // Une courbe de décélération douce évite l'effet de déplacement mécanique.
        CompositionEasingFunction easing = compositor.CreateCubicBezierEasingFunction(
            new Vector2(0.16f, 1f),
            new Vector2(0.3f, 1f));

        ScalarKeyFrameAnimation opacity = compositor.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(1f, 1f, easing);
        opacity.Duration = TimeSpan.FromMilliseconds(220);

        Vector3KeyFrameAnimation offset = compositor.CreateVector3KeyFrameAnimation();
        offset.InsertKeyFrame(1f, Vector3.Zero, easing);
        offset.Duration = TimeSpan.FromMilliseconds(260);

        visual.StartAnimation("Opacity", opacity);
        visual.StartAnimation("Offset", offset);
    }
}
