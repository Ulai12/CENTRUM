using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI.ViewManagement;

namespace Centrum;

/// <summary>
/// Micro-interactions légères exécutées par Windows Composition.
/// </summary>
internal static class MotionSystem
{
    internal static void PlayPageTransition(UIElement element, bool enabled)
    {
        Visual visual = ElementCompositionPreview.GetElementVisual(element);
        visual.StopAnimation("Opacity");
        visual.StopAnimation("Offset");
        visual.StopAnimation("Scale");

        if (!IsAnimationAllowed(enabled))
        {
            visual.Opacity = 1f;
            visual.Offset = Vector3.Zero;
            visual.Scale = Vector3.One;
            return;
        }

        Compositor compositor = visual.Compositor;
        visual.Opacity = 0.96f;
        visual.Offset = new Vector3(0f, 5f, 0f);
        visual.CenterPoint = new Vector3(
            (float)(element is FrameworkElement frameworkElement ? frameworkElement.ActualWidth / 2 : 0),
            (float)(element is FrameworkElement frameworkElement2 ? frameworkElement2.ActualHeight / 2 : 0),
            0f);
        visual.Scale = new Vector3(0.99f, 0.99f, 1f);

        CompositionEasingFunction easing = CreateEaseOut(compositor);
        ScalarKeyFrameAnimation opacity = compositor.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(1f, 1f, easing);
        opacity.Duration = TimeSpan.FromMilliseconds(200);

        Vector3KeyFrameAnimation offset = compositor.CreateVector3KeyFrameAnimation();
        offset.InsertKeyFrame(1f, Vector3.Zero, easing);
        offset.Duration = TimeSpan.FromMilliseconds(240);

        Vector3KeyFrameAnimation scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(1f, Vector3.One, easing);
        scale.Duration = TimeSpan.FromMilliseconds(240);

        visual.StartAnimation("Opacity", opacity);
        visual.StartAnimation("Offset", offset);
        visual.StartAnimation("Scale", scale);
    }

    internal static void AttachButtonMotion(Button button, Func<bool> isEnabled)
    {
        bool hovered = false;
        Visual visual = ElementCompositionPreview.GetElementVisual(button);
        visual.Scale = Vector3.One;

        button.PointerEntered += (_, _) =>
        {
            hovered = true;
            AnimateButtonScale(button, 1.012f, isEnabled());
        };

        button.PointerExited += (_, _) =>
        {
            hovered = false;
            AnimateButtonScale(button, 1f, isEnabled());
        };

        button.PointerPressed += (_, _) =>
            AnimateButtonScale(button, 0.985f, isEnabled());

        button.PointerReleased += (_, _) =>
            AnimateButtonScale(button, hovered ? 1.012f : 1f, isEnabled());

        button.PointerCanceled += (_, _) =>
            AnimateButtonScale(button, hovered ? 1.012f : 1f, isEnabled());

        button.PointerCaptureLost += (_, _) =>
            AnimateButtonScale(button, hovered ? 1.012f : 1f, isEnabled());

        button.IsEnabledChanged += (_, _) =>
        {
            if (!button.IsEnabled)
            {
                hovered = false;
                AnimateButtonScale(button, 1f, isEnabled());
            }
        };
    }

    internal static void ResetButtonMotion(Button button)
    {
        Visual visual = ElementCompositionPreview.GetElementVisual(button);
        visual.StopAnimation("Scale");
        visual.Scale = Vector3.One;
    }

    private static void AnimateButtonScale(Button button, float scale, bool enabled)
    {
        Visual visual = ElementCompositionPreview.GetElementVisual(button);
        visual.StopAnimation("Scale");

        if (!IsAnimationAllowed(enabled) || !button.IsEnabled)
        {
            visual.Scale = Vector3.One;
            return;
        }

        visual.CenterPoint = new Vector3(
            (float)(button.ActualWidth / 2),
            (float)(button.ActualHeight / 2),
            0f);

        Vector3KeyFrameAnimation animation = visual.Compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(1f, new Vector3(scale, scale, 1f), CreateEaseOut(visual.Compositor));
        animation.Duration = TimeSpan.FromMilliseconds(115);
        visual.StartAnimation("Scale", animation);
    }

    private static CompositionEasingFunction CreateEaseOut(Compositor compositor) =>
        compositor.CreateCubicBezierEasingFunction(
            new Vector2(0.16f, 1f),
            new Vector2(0.3f, 1f));

    private static bool IsAnimationAllowed(bool enabled)
    {
        if (!enabled) return false;

        try
        {
            return new UISettings().AnimationsEnabled;
        }
        catch
        {
            // En cas d'indisponibilité de l'état système, privilégier le comportement accessible sans animation.
            return false;
        }
    }
}
