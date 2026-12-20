#if DEBUG
using static A7R5Toolbox.Values;
namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private Microsoft.UI.Xaml.Controls.ComboBox? demoStatus;
    private static readonly string TestFolder = Path.Combine(AppContext.BaseDirectory, "test-profile");
    private static readonly string? PreviewDir = Environment.GetEnvironmentVariable("R5_TEST_ROOT") ??
        (Directory.Exists(TestFolder) ? TestFolder : null);
    private async Task Preview()
    {
        try
        {
            File.WriteAllText(Path.Combine(PreviewDir!, "preview_error.txt"), "");
            await Task.Delay(950);
            await SavePage("home");
            if (Environment.GetEnvironmentVariable("R5_TEST_091")=="1")
            {
                await Visit(9);
                await Task.Delay(450); await SavePage("firmware");
                await Visit(1);
                BodyVersion.Text="4.46";
                Refresh();
                if(MainNo!="4.47" || RescueNo!="4.48")throw new Exception("Standard pair");
                await Task.Delay(450); await SavePage("standard");
                BodyVersion.Text="4.52"; Mode.SelectedIndex=1;
                MainNumber.Text="4.60";BackupNumber.Text="4.72";
                Refresh();
                if(MainNo!="4.60" || RescueNo!="4.72")throw new Exception("Custom pair");
                await Task.Delay(450); await SavePage("custom");
                await Visit(2);
                await Task.Delay(700); await SavePage("filter");
                previewFilter!("哈苏",true);
                await Task.Delay(450); await SavePage("hasselblad");
                await Visit(8);
                await Task.Delay(450); await SavePage("sound");
                File.WriteAllText(Path.Combine(PreviewDir!, "passed.txt"),"PASS");
                return;
            }
            if (Directory.Exists(Path.Combine(PreviewDir!, "InstallRuntime")))
            {
                var native = new InstallFlow(PreviewDir!, Path.Combine(AppContext.BaseDirectory, "InstallBackend", "backend.py"));
                var ready = await native.Run("info", _ => {});
                if (!ready.GetProperty("task_complete").GetBoolean()) throw new Exception("Native backend info failed");
            }
            if (Environment.GetEnvironmentVariable("R5_TEST_R5") is string a &&
               Environment.GetEnvironmentVariable("R5_TEST_CR") is string b)
            {
                await FullPreview(a, b,
                    Environment.GetEnvironmentVariable("R5_PREVIEW_ONLY") == "1");
            }
            Nav.SelectedIndex = FirstInstallPreference.FiltersTab;
            await Task.Delay(900);
            await SavePage("filters");
            previewFilter!("哈苏", true);
            await Task.Delay(550);
            await SavePage("filter-list");
            previewFilter("", false);
            Nav.SelectedIndex = FirstInstallPreference.InstallTab;
            await Task.Delay(700);
            for (int n = 0; busy && n < 180; n++) await Task.Delay(250);
            if (busy) throw new TimeoutException("Local runtime preparation timeout");
            await SavePage("install");
            if (demoReview == null || !(await setup.Info()).GetProperty("readOnly").GetBoolean())
                throw new Exception("Setup check unavailable");
            var fixture = Path.Combine(PreviewDir!, "sample-tasks");
            if (Directory.Exists(fixture))
            {
                await demoReview(fixture);
                await Task.Delay(200);
                Scroller.ChangeView(null, Scroller.ScrollableHeight, null, true);
                await Task.Delay(450);
                await SavePage("records");
            }
            if (demoInstall == null) throw new Exception("Install selector missing");
            demoInstall.SelectedIndex = 1;
            await Task.Delay(650);
            await SavePage("card");
            Nav.SelectedIndex = 3;
            await Task.Delay(1350);
            await SavePage("guide");
            if (demoStatus == null) throw new Exception("Recovery selector missing");
            demoStatus.SelectedIndex = 2;
            await Task.Delay(350);
            await SavePage("rescue");
            Nav.SelectedIndex = 4;
            await Task.Delay(450);
            await SavePage("history");
            Nav.SelectedIndex = 5;
            await Task.Delay(450);
            await SavePage("verify");
            Nav.SelectedIndex = 6;
            await Task.Delay(450);
            await SavePage("help");
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(PreviewDir!, "preview_error.txt"), ex.ToString()); }
        finally { Close(); }
    }
    private async Task FullPreview(string a, string b, bool previewOnly)
    {
        const string sample = "我的 A7R V";
        await core.Call(["profile", "--camera=" + sample, "--current", "4.44"]);
        await Reload(sample);
        await Guard(() => AddFiles([b, a]));
        Mode.SelectedIndex = 0;
        if (!Generate.IsEnabled || MainNo != "4.45" || RescueNo != "4.46") throw new Exception("File or version selection failed.");
        await Task.Delay(300);
        await SavePage("ready");
        if (previewOnly) return;
        Mode.SelectedIndex = 1;
        await Task.Delay(150);
        MainNumber.Text = "4.77"; BackupNumber.Text = "4.76";
        if (Generate.IsEnabled || Invalid() == null) throw new Exception($"Invalid plan accepted. {MainNo}, {RescueNo}, {Invalid()}, {Generate.IsEnabled}");
        Mode.SelectedIndex = 0;
        string folder = Path.Combine(PreviewDir!, "test-" + Guid.NewGuid().ToString("N"));
        AutoSwitch.IsOn = false;
        if (Selection != 14) throw new Exception("Auto switch");
        SetBusy(true);
        try
        {
            await GeneratePair(sample, "4.44", MainNo, RescueNo, folder);
            AutoSwitch.IsOn = true;
            if (Heading.Text != "两份固件均已校验通过") throw new Exception("Verification failed.");
            SetBusy(false);
            await Task.Delay(250);
            await SavePage("result");
            var state = await core.Call(["history", "--camera=" + sample]);
            if (state.GetProperty("camera").TextOf("current") != "4.44" || state.GetProperty("packages").GetArrayLength() < 2)
                throw new Exception("Unexpected profile.");
            string pair = Directory.GetFiles(folder, "pair.json", SearchOption.AllDirectories).Single();
            using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(pair));
            foreach (var art in manifest.RootElement.GetProperty("artifacts").EnumerateArray())
            {
                string relative = art.GetProperty("file").GetString()!;
                string file = Path.Combine(Path.GetDirectoryName(pair)!, relative);
                var verified = await core.Call(["verify", file, "--role", art.GetProperty("role").GetString()!, "--version", art.GetProperty("version").GetString()!]);
                if (verified.TextOf("sha256") != art.TextOf("sha256") || verified.TextOf("baseline") != art.TextOf("baseline")) throw new Exception("Offline recheck failed");
            }
            File.Copy(pair, Path.Combine(PreviewDir!, "test-pair.json"), true);
        }
        finally
        {
            SetBusy(false);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
    private async Task SavePage(string name)
    {
        var image = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
        await image.RenderAsync(Root, (int)(Root.ActualWidth / Root.XamlRoot.RasterizationScale), (int)(Root.ActualHeight / Root.XamlRoot.RasterizationScale));
        var pixels = await image.GetPixelsAsync();
        var data = new byte[pixels.Length];
        using var reader = Windows.Storage.Streams.DataReader.FromBuffer(pixels);
        reader.ReadBytes(data);
        using var target = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, target);
        encoder.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore,
            (uint)image.PixelWidth, (uint)image.PixelHeight, 96, 96, data);
        await encoder.FlushAsync();
        target.Seek(0);
        using var output = File.Create(Path.Combine(PreviewDir!, name + ".png"));
        await target.AsStreamForRead().CopyToAsync(output);
    }
}
#endif
