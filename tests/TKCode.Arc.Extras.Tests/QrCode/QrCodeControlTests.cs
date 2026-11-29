using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Localization;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using TKCode.Arc.Qr;

namespace TKCode.Arc.Tests.QrCodes;

/// <summary>
/// Headless UI tests for <see cref="QrCode"/>: preset sizes, compact density, bordered/borderless variants,
/// scannable vs adaptive color schemes, centered icon excavation and ECC boost, status overlays, keyboard refresh,
/// localization, accessible name privacy, template null-safety, and SVG/bitmap export.
/// </summary>
public class QrCodeControlTests
{
    [AvaloniaFact]
    public void Preset_Sizes_Follow_Tokens_And_Respect_Compact_Density()
    {
        var sm = new QrCode { Value = "https://tkcode.si", Size = ControlSize.Small };
        var md = new QrCode { Value = "https://tkcode.si", Size = ControlSize.Medium };
        var lg = new QrCode { Value = "https://tkcode.si", Size = ControlSize.Large };
        var panel = new StackPanel { Children = { sm, md, lg } };
        var window = TestHelpers.Show(panel);
        try
        {
            sm.Bounds.Width.ShouldBe(128);
            md.Bounds.Width.ShouldBe(180);
            lg.Bounds.Width.ShouldBe(240);
            sm.Classes.Contains(QrCode.SmallPseudoClass).ShouldBeTrue();
            lg.Classes.Contains(QrCode.LargePseudoClass).ShouldBeTrue();

            ArcTheme.Apply(t => t.Compact());
            Dispatcher.UIThread.RunJobs();
            panel.UpdateLayout();

            sm.Bounds.Width.ShouldBe(104);
            md.Bounds.Width.ShouldBe(144);
            lg.Bounds.Width.ShouldBe(196);
            sm.Bounds.Width.ShouldBeLessThan(md.Bounds.Width);
            md.Bounds.Width.ShouldBeLessThan(lg.Bounds.Width);
        }
        finally
        {
            ArcTheme.Apply(t => t.Density(ArcDensity.Default));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Variant_Switches_Between_Bordered_And_Borderless()
    {
        var qr = new QrCode { Value = "https://tkcode.si" };
        var window = TestHelpers.Show(qr);
        try
        {
            var surface = TestHelpers.Descendant<Border>(qr, QrCode.SurfacePart);
            qr.Classes.Contains(QrCode.BorderlessPseudoClass).ShouldBeFalse();
            surface.Padding.Left.ShouldBeGreaterThan(0);
            surface.BorderThickness.Left.ShouldBeGreaterThan(0);
            surface.CornerRadius.TopLeft.ShouldBeGreaterThan(0);

            qr.Variant = QrCodeVariant.Borderless;
            Dispatcher.UIThread.RunJobs();

            qr.Classes.Contains(QrCode.BorderlessPseudoClass).ShouldBeTrue();
            surface.Padding.ShouldBe(new Thickness(0));
            surface.BorderThickness.ShouldBe(new Thickness(0));
            surface.CornerRadius.ShouldBe(new CornerRadius(0));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Scannable_Scheme_Keeps_High_Contrast_In_Dark_Mode_While_Adaptive_Follows_Theme()
    {
        var scannable = new QrCode { Value = "https://tkcode.si", ColorScheme = QrColorScheme.Scannable };
        var adaptive = new QrCode { Value = "https://tkcode.si", ColorScheme = QrColorScheme.Adaptive };
        var panel = new StackPanel { Children = { scannable, adaptive } };
        var window = TestHelpers.Show(panel);
        try
        {
            ArcTheme.Apply(t => t.Appearance(ArcAppearance.Dark));
            Dispatcher.UIThread.RunJobs();

            var scanFg = ((ISolidColorBrush)scannable.Foreground!).Color;
            var scanBg = ((ISolidColorBrush)scannable.Background!).Color;
            // Scannable keeps dark modules on a light background even in dark mode.
            ((int)scanFg.R + scanFg.G + scanFg.B).ShouldBeLessThan(200);
            ((int)scanBg.R + scanBg.G + scanBg.B).ShouldBeGreaterThan(600);

            var adaptFg = ((ISolidColorBrush)adaptive.Foreground!).Color;
            var adaptBg = ((ISolidColorBrush)adaptive.Background!).Color;
            // Adaptive follows dark theme tokens (light foreground on dark surface).
            adaptive.Classes.Contains(QrCode.AdaptivePseudoClass).ShouldBeTrue();
            ((int)adaptFg.R + adaptFg.G + adaptFg.B).ShouldBeGreaterThan(500);
            ((int)adaptBg.R + adaptBg.G + adaptBg.B).ShouldBeLessThan(200);
        }
        finally
        {
            ArcTheme.Apply(t => t.Appearance(ArcAppearance.Light));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Centered_Icon_Boosts_Ecc_To_High_Excavates_Canvas_And_Never_Builds_Null_Template()
    {
        var probe = new NullTemplateProbe<string>();
        var qr = new QrCode
        {
            Value = "https://github.com/AIDotNet/TKCode.Arc/releases/latest",
            ErrorCorrectionLevel = QrErrorCorrectionLevel.Low,
            BoostErrorCorrection = true,
            CenterContentTemplate = probe.Template
        };
        var window = TestHelpers.Show(qr);
        try
        {
            var canvas = TestHelpers.Descendant<QrCodeCanvas>(qr, QrCode.CanvasPart);
            canvas.ExcavationFraction.ShouldBe(0);
            qr.Classes.Contains(QrCode.HasIconPseudoClass).ShouldBeFalse();
            probe.NullBuilds.ShouldBe(0);

            qr.CenterContent = "ARC";
            Dispatcher.UIThread.RunJobs();

            qr.Classes.Contains(QrCode.HasIconPseudoClass).ShouldBeTrue();
            qr.ActualErrorCorrectionLevel.ShouldBe(QrErrorCorrectionLevel.High);
            canvas.ExcavationFraction.ShouldBeGreaterThan(0);
            probe.Built.Count.ShouldBeGreaterThan(0);
            probe.NullBuilds.ShouldBe(0);

            qr.CenterContent = null;
            Dispatcher.UIThread.RunJobs();

            qr.Classes.Contains(QrCode.HasIconPseudoClass).ShouldBeFalse();
            canvas.ExcavationFraction.ShouldBe(0);
            probe.NullBuilds.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Status_Overlay_Triggers_Refresh_Event_And_Command_Via_Keyboard()
    {
        int refreshedCount = 0;
        object? receivedParam = null;
        var qr = new QrCode
        {
            Value = "session-token-123",
            Status = QrCodeStatus.Active,
            RefreshCommand = new TestCommand(p => receivedParam = p),
            RefreshCommandParameter = "session-42"
        };
        qr.Refreshed += (_, _) => refreshedCount++;

        var window = TestHelpers.Show(qr);
        try
        {
            // Active mode creates no status overlay or refresh button.
            qr.GetVisualDescendants().OfType<QrCodeRefreshButton>().ShouldBeEmpty();

            qr.Status = QrCodeStatus.Expired;
            Dispatcher.UIThread.RunJobs();

            qr.Classes.Contains(QrCode.ExpiredPseudoClass).ShouldBeTrue();
            var refreshBtn = TestHelpers.Descendant<QrCodeRefreshButton>(qr, QrCode.RefreshButtonPart);
            refreshBtn.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            refreshedCount.ShouldBe(1);
            receivedParam.ShouldBe("session-42");

            // Switching to Scanned removes the refresh button and sets :scanned.
            qr.Status = QrCodeStatus.Scanned;
            Dispatcher.UIThread.RunJobs();
            qr.Classes.Contains(QrCode.ScannedPseudoClass).ShouldBeTrue();
            qr.GetVisualDescendants().OfType<QrCodeRefreshButton>().ShouldBeEmpty();

            // Switching back to Active hides the overlay cleanly.
            qr.Status = QrCodeStatus.Active;
            Dispatcher.UIThread.RunJobs();
            qr.Classes.Contains(QrCode.ExpiredPseudoClass).ShouldBeFalse();
            qr.Classes.Contains(QrCode.ScannedPseudoClass).ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void StatusContentTemplate_Is_Never_Built_With_Null()
    {
        var probe = new NullTemplateProbe<string>();
        var qr = new QrCode
        {
            Value = "https://tkcode.si",
            StatusContentTemplate = probe.Template
        };
        var window = TestHelpers.Show(qr);
        try
        {
            qr.StatusContent = "Custom expired";
            qr.Status = QrCodeStatus.Expired;
            Dispatcher.UIThread.RunJobs();

            probe.Built.Count.ShouldBeGreaterThan(0);
            probe.NullBuilds.ShouldBe(0);

            qr.StatusContent = null;
            qr.Status = QrCodeStatus.Active;
            Dispatcher.UIThread.RunJobs();
            probe.NullBuilds.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Oversized_Value_Degrades_Gracefully_To_Error_State_And_Fires_Encoded()
    {
        QrCodeEncodedEventArgs? lastArgs = null;
        var qr = new QrCode { MaxVersion = 1 };
        qr.Encoded += (_, e) => lastArgs = e;

        var window = TestHelpers.Show(qr);
        try
        {
            qr.Value = new string('Z', 200);
            Dispatcher.UIThread.RunJobs();

            lastArgs.ShouldNotBeNull();
            lastArgs.IsSuccess.ShouldBeFalse();
            lastArgs.Error.ShouldBe(QrEncodeError.DataTooLong);
            qr.Matrix.ShouldBeNull();
            qr.Version.ShouldBe(0);
            qr.EncodeError.ShouldBe(QrEncodeError.DataTooLong);
            qr.Classes.Contains(QrCode.ErrorPseudoClass).ShouldBeTrue();
            TestHelpers.Descendant<QrCodeRefreshButton>(qr, QrCode.RefreshButtonPart).ShouldNotBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Accessible_Name_Never_Leaks_Sensitive_Value_And_Follows_Language()
    {
        const string secret = "otpauth://totp/TKCode:alice?secret=SUPERSECRETKEY123&issuer=TKCode";
        var qr = new QrCode { Value = secret };
        var window = TestHelpers.Show(qr);
        try
        {
            var defaultName = AutomationProperties.GetName(qr).ShouldNotBeNull();
            defaultName.ShouldBe("QR code");
            defaultName.ShouldNotContain("SUPERSECRETKEY123");

            ArcLanguageManager.Current!.Set(LanguageTags.ZhCN);
            Dispatcher.UIThread.RunJobs();
            AutomationProperties.GetName(qr).ShouldBe("二维码");

            qr.Status = QrCodeStatus.Expired;
            Dispatcher.UIThread.RunJobs();
            var expiredName = AutomationProperties.GetName(qr).ShouldNotBeNull();
            expiredName.ShouldContain("二维码");
            expiredName.ShouldContain("已过期");

            qr.AccessibleLabel = "Two-factor setup code";
            Dispatcher.UIThread.RunJobs();
            AutomationProperties.GetName(qr).ShouldNotBeNull().ShouldStartWith("Two-factor setup code");
        }
        finally
        {
            ArcLanguageManager.Current?.Set(LanguageTags.EnUS);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Export_ToSvg_And_RenderToBitmap_Work_With_Current_Style()
    {
        var qr = new QrCode
        {
            Value = "https://tkcode.si",
            ModuleShape = QrModuleShape.Rounded,
            FinderShape = QrFinderShape.Circle,
            FinderBrush = new SolidColorBrush(Color.Parse("#2563EB"))
        };
        var window = TestHelpers.Show(qr);
        try
        {
            var svg = qr.ToSvg();
            svg.ShouldStartWith("<svg ");
            svg.ShouldContain("#2563EB");

            using var bitmap = qr.RenderToBitmap(256);
            bitmap.PixelSize.Width.ShouldBe(256);
            bitmap.PixelSize.Height.ShouldBe(256);

            Should.Throw<ArgumentOutOfRangeException>(() => qr.RenderToBitmap(0));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void BeginInit_EndInit_Coalesces_Multiple_Encoding_Properties_Into_Single_Encode()
    {
        int encodeCount = 0;
        var qr = new QrCode();
        qr.Encoded += (_, _) => encodeCount++;

        qr.BeginInit();
        qr.Value = "https://github.com/AIDotNet/TKCode.Arc";
        qr.ErrorCorrectionLevel = QrErrorCorrectionLevel.Quartile;
        qr.MinVersion = 3;
        qr.CenterContent = "ARC";
        qr.EndInit();

        encodeCount.ShouldBe(1);
        qr.Matrix.ShouldNotBeNull();
        qr.Version.ShouldBeGreaterThanOrEqualTo(3);
        qr.ActualErrorCorrectionLevel.ShouldBe(QrErrorCorrectionLevel.High);
    }

    private sealed class TestCommand : ICommand
    {
        private readonly Action<object?> _execute;

        public TestCommand(Action<object?> execute) => _execute = execute;

        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => _execute(parameter);
    }
}
