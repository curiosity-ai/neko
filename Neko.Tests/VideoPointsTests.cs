using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Neko.Builder;
using NUnit.Framework;

namespace Neko.Tests
{
    /// <summary>
    /// The point cloud of video mode (<c>points="drawing.svg"</c> on a scene): the builder
    /// inlines each drawing once and marks its scenes; in a browser the runtime samples the
    /// drawings, paints the cloud from the video's clock (the same time, the same frame),
    /// lands the Signal point on the key the scene names, and takes its colors from the
    /// scene's ground. Browser tests skip when Playwright's Chromium is unavailable.
    /// </summary>
    [TestFixture]
    public class VideoPointsTests
    {
        private string _inputDir;
        private string _outDir;

        // Two squares side by side: "a" outlined, "b" filled. The second drawing keeps "a" and moves it.
        private const string First = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 200 100\"><rect data-k=\"a\" x=\"10\" y=\"10\" width=\"80\" height=\"80\" data-label=\"PART A\"/><rect data-k=\"b\" x=\"110\" y=\"10\" width=\"80\" height=\"80\" data-fill=\"true\"/></svg>";
        private const string Second = "<?xml version=\"1.0\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 200 100\"><circle data-k=\"a\" cx=\"100\" cy=\"50\" r=\"40\"/><rect data-anchor=\"true\" x=\"20\" y=\"20\" width=\"10\" height=\"10\"/></svg>";

        [OneTimeSetUp]
        public void Setup()
        {
            _inputDir = Path.Combine(Path.GetTempPath(), "neko-points-in-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_inputDir, "videos", "art"));
            File.WriteAllText(Path.Combine(_inputDir, "neko.yml"), "url: https://example.com\nbranding:\n  title: Demo\n");
            File.WriteAllText(Path.Combine(_inputDir, "index.md"), "# Home\n");
            File.WriteAllText(Path.Combine(_inputDir, "videos", "art", "first.svg"), First);
            File.WriteAllText(Path.Combine(_inputDir, "videos", "art", "second.svg"), Second);
            File.WriteAllText(Path.Combine(_inputDir, "videos", "points.md"), @"---
title: Points
video:
  theme: curiosity
  size: 960x540
  fps: 12
  transition: fade
---

--- {points=""art/first.svg"" points-signal=""b"" points-label=""PART B"" points-move=""none""}

## Two parts

--- {points=""art/second.svg"" ground=""ink""}

## One part

--- {points=""art/first.svg"" ground=""deep"" points-into=""a""}

## Back again

--- {ground=""paper""}

## No points
");
            File.WriteAllText(Path.Combine(_inputDir, "videos", "missing.md"), @"---
title: Missing
video:
  theme: curiosity
---

--- {points=""art/nowhere.svg""}

## Nothing to draw
");
            _outDir = Path.Combine(Path.GetTempPath(), "neko-points-out-" + Guid.NewGuid().ToString("N"));
            new SiteBuilder(_inputDir, _outDir).BuildAsync().GetAwaiter().GetResult();
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            try { Directory.Delete(_inputDir, true); } catch (IOException) { }
            try { Directory.Delete(_outDir, true); } catch (IOException) { }
        }

        private string Html(string name) => File.ReadAllText(Path.Combine(_outDir, "videos", name + ".html"));

        [Test]
        public void Drawings_AreInlinedOnce_AndTheScenesMarked()
        {
            var html = Html("points");
            Assert.That(Regex.Matches(html, "<div data-points-src=\"").Count, Is.EqualTo(2), "first.svg is used twice but inlined once");
            Assert.That(html, Does.Contain("<div class=\"nv-points-lib\" aria-hidden=\"true\">"));
            Assert.That(html, Does.Contain("<canvas class=\"nv-points\" aria-hidden=\"true\"></canvas>"));
            Assert.That(html, Does.Contain("window.nekoVideoPoints = {"), "the runtime ships with a video that has points");
            Assert.That(html, Does.Not.Contain("<?xml"), "the prologue of an SVG file is dropped");
            Assert.That(html, Does.Contain("data-points=\"0\" data-points-signal=\"b\" data-points-label=\"PART B\" data-points-move=\"none\""));
            Assert.That(html, Does.Contain("data-points=\"0\" data-points-into=\"a\""));
            Assert.That(Regex.IsMatch(html, "id=\"scene-4\"[^>]*data-points"), Is.False, "a scene without points is not marked");
        }

        [Test]
        public void PointScenes_HoldLongEnoughForTheTravel()
        {
            var html = Html("points");
            var durations = Regex.Matches(html, "class=\"nv-scene\" id=\"scene-(\\d)\"[^>]*data-duration=\"([\\d.]+)\"");
            Assert.That(durations.Count, Is.EqualTo(4));
            for (var i = 0; i < 3; i++) Assert.That(double.Parse(durations[i].Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), Is.GreaterThanOrEqualTo(5));
        }

        [Test]
        public void MissingDrawing_DrawsNothing_AndShipsNoRuntime()
        {
            var html = Html("missing");
            Assert.That(html, Does.Not.Contain("<div class=\"nv-points-lib\""));
            Assert.That(html, Does.Not.Contain("window.nekoVideoPoints = {"));
            Assert.That(html, Does.Not.Contain("data-points="));
        }

        private static async Task<(IPlaywright, IBrowser)> LaunchAsync()
        {
            try
            {
                var pw = await Playwright.CreateAsync();
                var launch = new BrowserTypeLaunchOptions { Headless = true, Args = new[] { "--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE localhost" } };
                var exe = Environment.GetEnvironmentVariable("NEKO_TEST_CHROMIUM");
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) launch.ExecutablePath = exe;
                return (pw, await pw.Chromium.LaunchAsync(launch));
            }
            catch (Exception ex)
            {
                Assert.Ignore($"Playwright browser unavailable: {ex.Message}");
                throw;
            }
        }

        private async Task<IPage> OpenAsync(IBrowser browser)
        {
            var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 960, Height = 540 } });
            await page.GotoAsync(new Uri(Path.Combine(_outDir, "videos", "points.html")).AbsoluteUri + "#render");
            await page.WaitForFunctionAsync("() => window.nekoVideo && window.nekoVideo.isReady", null, new() { PollingInterval = 50, Timeout = 30000 });
            return page;
        }

        // The colors painted on the points canvas, and where the Signal blue is.
        private const string CensusJs = @"() => {
            const c = document.querySelector('canvas.nv-points');
            const d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data;
            let painted = 0, blue = 0, bx = 0, by = 0, hash = 0;
            for (let i = 0; i < d.length; i += 4) {
                if (d[i + 3] === 0) continue;
                painted++;
                hash = (hash * 31 + d[i] + d[i + 1] * 7 + d[i + 2] * 13 + (i >> 2)) | 0;
                if (d[i] === 47 && d[i + 1] === 107 && d[i + 2] === 255 && d[i + 3] === 255) { blue++; bx += (i >> 2) % c.width; by += Math.floor((i >> 2) / c.width); }
            }
            return { painted, blue, bx: blue ? bx / blue : -1, by: blue ? by / blue : -1, hash, w: c.width };
        }";

        [Test]
        public async Task Cloud_IsPainted_WithTheSignalOnItsKey()
        {
            var (pw, browser) = await LaunchAsync();
            try
            {
                var page = await OpenAsync(browser);
                await page.EvaluateAsync("() => window.nekoVideo.seek(1.5)");
                var c = await page.EvaluateAsync<Census>(CensusJs);
                Assert.That(c.Painted, Is.GreaterThan(2000), "the first drawing is painted");
                Assert.That(c.Blue, Is.GreaterThan(50), "one Signal square, 14 px");
                // Box: x 400..912, y 85..463 for a 960x540 frame; the drawing (2:1) sits centred in it, "b" on its right half.
                Assert.That(c.Bx, Is.GreaterThan(656).And.LessThan(912), "the Signal sits on part b");
            }
            finally { await browser.CloseAsync(); pw.Dispose(); }
        }

        [Test]
        public async Task SameTime_PaintsTheSameCloud_InAnyOrder()
        {
            var (pw, browser) = await LaunchAsync();
            try
            {
                var page = await OpenAsync(browser);
                var start = await page.EvaluateAsync<double>("() => +document.getElementById('scene-2').dataset.start");
                var mid = (start + 0.9).ToString(System.Globalization.CultureInfo.InvariantCulture);
                await page.EvaluateAsync($"() => window.nekoVideo.seek({mid})");
                var first = await page.EvaluateAsync<Census>(CensusJs);
                await page.EvaluateAsync("() => window.nekoVideo.seek(window.nekoVideo.duration)");
                await page.EvaluateAsync("() => window.nekoVideo.seek(0.3)");
                await page.EvaluateAsync($"() => window.nekoVideo.seek({mid})");
                var second = await page.EvaluateAsync<Census>(CensusJs);
                Assert.That(second.Hash, Is.EqualTo(first.Hash), "the cloud is a pure function of time");

                await page.EvaluateAsync($"() => window.nekoVideo.seek({(start + 4.5).ToString(System.Globalization.CultureInfo.InvariantCulture)})");
                var settled = await page.EvaluateAsync<Census>(CensusJs);
                Assert.That(settled.Hash, Is.Not.EqualTo(first.Hash), "the points travel, then settle");
            }
            finally { await browser.CloseAsync(); pw.Dispose(); }
        }

        [Test]
        public async Task Ground_PicksTheTreatment_AndAPlainSceneClearsTheCloud()
        {
            var (pw, browser) = await LaunchAsync();
            try
            {
                var page = await OpenAsync(browser);
                double Start(int n) => page.EvaluateAsync<double>($"() => +document.getElementById('scene-{n}').dataset.start").GetAwaiter().GetResult();
                string At(double t) => t.ToString(System.Globalization.CultureInfo.InvariantCulture);

                // On ink the points glow blue and the Signal turns paper.
                await page.EvaluateAsync($"() => window.nekoVideo.seek({At(Start(3) - 0.2)})");
                var glow = await page.EvaluateAsync<Census>(CensusJs);
                Assert.That(glow.Blue, Is.Zero, "no Signal blue square on ink");
                var bluish = await page.EvaluateAsync<int>(@"() => {
                    const c = document.querySelector('canvas.nv-points'), d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data;
                    let n = 0; for (let i = 0; i < d.length; i += 4) if (d[i + 3] > 0 && d[i + 2] > d[i] + 40) n++; return n; }");
                Assert.That(bluish, Is.GreaterThan(500), "glow points are blue");

                // The blueprint scene draws its grid on its own ground.
                var grid = await page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('scene-3')).backgroundImage");
                Assert.That(grid, Does.Contain("linear-gradient"));

                // A scene with no points: the cloud fades out with its transition and is gone after it.
                await page.EvaluateAsync($"() => window.nekoVideo.seek({At(Start(4) + 1.5)})");
                var gone = await page.EvaluateAsync<Census>(CensusJs);
                Assert.That(gone.Painted, Is.Zero);
            }
            finally { await browser.CloseAsync(); pw.Dispose(); }
        }

        public class Census
        {
            public int Painted { get; set; }
            public int Blue { get; set; }
            public double Bx { get; set; }
            public double By { get; set; }
            public int Hash { get; set; }
            public int W { get; set; }
        }
    }
}
