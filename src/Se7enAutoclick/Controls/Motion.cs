using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Se7enAutoclick.Controls;

/// <summary>
/// Courbe cubic-bezier de la DA console (WPF n'en a pas) : <c>--ease (.2,.9,.25,1)</c> et <c>--spring (.34,1.5,.64,1)</c>.
/// En XAML : <c>&lt;c:BezierEase X1=".2" Y1=".9" X2=".25" Y2="1" /&gt;</c> ou les instances <see cref="Smooth"/> / <see cref="Spring"/>.
/// </summary>
public sealed class BezierEase : EasingFunctionBase
{
    public static BezierEase Smooth => Make(.2, .9, .25, 1);
    public static BezierEase Spring => Make(.34, 1.5, .64, 1);

    // Propriétés de dépendance : une courbe posée dans un Storyboard est clonée et gelée, il faut qu'elles suivent.
    public static readonly DependencyProperty X1Property = DependencyProperty.Register(nameof(X1), typeof(double), typeof(BezierEase), new PropertyMetadata(.2));
    public static readonly DependencyProperty Y1Property = DependencyProperty.Register(nameof(Y1), typeof(double), typeof(BezierEase), new PropertyMetadata(.9));
    public static readonly DependencyProperty X2Property = DependencyProperty.Register(nameof(X2), typeof(double), typeof(BezierEase), new PropertyMetadata(.25));
    public static readonly DependencyProperty Y2Property = DependencyProperty.Register(nameof(Y2), typeof(double), typeof(BezierEase), new PropertyMetadata(1.0));
    public double X1 { get => (double)GetValue(X1Property); set => SetValue(X1Property, value); }
    public double Y1 { get => (double)GetValue(Y1Property); set => SetValue(Y1Property, value); }
    public double X2 { get => (double)GetValue(X2Property); set => SetValue(X2Property, value); }
    public double Y2 { get => (double)GetValue(Y2Property); set => SetValue(Y2Property, value); }

    public BezierEase() => EasingMode = EasingMode.EaseIn; // EaseInCore est la courbe telle quelle

    private static BezierEase Make(double x1, double y1, double x2, double y2)
    {
        var e = new BezierEase { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 };
        e.Freeze();
        return e;
    }

    protected override double EaseInCore(double t)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        // t est l'abscisse : on cherche le paramètre u tel que x(u) = t (Newton, puis dichotomie de secours)
        double u = t;
        for (int i = 0; i < 6; i++)
        {
            double x = Bez(u, X1, X2) - t, d = Deriv(u, X1, X2);
            if (Math.Abs(x) < 1e-5) return Bez(u, Y1, Y2);
            if (Math.Abs(d) < 1e-6) break;
            u -= x / d;
        }
        double lo = 0, hi = 1;
        u = t;
        for (int i = 0; i < 24; i++)
        {
            double x = Bez(u, X1, X2);
            if (Math.Abs(x - t) < 1e-5) break;
            if (x < t) lo = u; else hi = u;
            u = (lo + hi) / 2;
        }
        return Bez(u, Y1, Y2);
    }

    private static double Bez(double u, double p1, double p2) => ((1 - 3 * p2 + 3 * p1) * u + (3 * p2 - 6 * p1)) * u * u + 3 * p1 * u;
    private static double Deriv(double u, double p1, double p2) => 3 * (1 - 3 * p2 + 3 * p1) * u * u + 2 * (3 * p2 - 6 * p1) * u + 3 * p1;

    protected override Freezable CreateInstanceCore() => new BezierEase();
}

/// <summary>
/// Navigation façon console. <see cref="KeyNavProperty"/> (héritée) passe à vrai dès qu'on navigue au clavier
/// (Tab, flèches) et à faux au premier clic : le liseré de focus et le léger grossissement ne s'affichent qu'au clavier.
/// </summary>
public static class ConsoleNav
{
    public static readonly DependencyProperty KeyNavProperty = DependencyProperty.RegisterAttached("KeyNav", typeof(bool), typeof(ConsoleNav),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetKeyNav(DependencyObject o) => (bool)o.GetValue(KeyNavProperty);
    public static void SetKeyNav(DependencyObject o, bool v) => o.SetValue(KeyNavProperty, v);

    /// <summary>Faut-il réduire les animations (réglage Windows « Afficher les animations » coupé) ?</summary>
    public static bool ReducedMotion => !SystemParameters.ClientAreaAnimation;

    /// <summary>Branche le suivi clavier / souris sur une fenêtre.</summary>
    public static void Attach(Window w)
    {
        w.PreviewKeyDown += (_, e) =>
        {
            if ((e.Key is Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down) && !GetKeyNav(w)) SetKeyNav(w, true);
        };
        w.PreviewMouseDown += (_, _) => { if (GetKeyNav(w)) SetKeyNav(w, false); };
    }

    /// <summary>Entrée d'un écran : glissé de 26 px + fondu, 300 ms, courbe --ease (transform et opacité seulement).</summary>
    public static void SlideIn(FrameworkElement page, int direction)
    {
        if (ReducedMotion) { page.Opacity = 1; page.RenderTransform = Transform.Identity; return; }
        var tt = new TranslateTransform(26 * Math.Sign(direction == 0 ? 1 : direction), 0);
        page.RenderTransform = tt;
        var d = new Duration(TimeSpan.FromMilliseconds(300));
        tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, d) { EasingFunction = BezierEase.Smooth });
        page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(220))) { EasingFunction = BezierEase.Smooth });
    }

    /// <summary>Petit « pop » au ressort (scale 0.96 → 1) pour un élément qui apparaît.</summary>
    public static void Pop(FrameworkElement e)
    {
        if (ReducedMotion) return;
        e.RenderTransformOrigin = new Point(.5, .5);
        var s = new ScaleTransform(.96, .96);
        e.RenderTransform = s;
        var a = new DoubleAnimation(1, new Duration(TimeSpan.FromMilliseconds(320))) { EasingFunction = BezierEase.Spring };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    /// <summary>Premier élément focalisable d'un écran (pour y poser le focus clavier).</summary>
    public static void FocusFirst(DependencyObject root)
    {
        if (root is UIElement u) u.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
}
