using System.IO;
using NUnit.Framework;
using Neko.Builder;
using Neko.Configuration;

namespace Neko.Tests
{
    // `tesserae.failOnError`: the setting is read from neko.yml, a sub-project that
    // leaves it unset inherits it, and the end-of-build check stays quiet when no
    // sample failed. The failing path itself needs the Transpose toolchain and a
    // Tesserae package, so it is covered by building a site, not here.
    public class TesseraeFailOnErrorTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "neko-failonerror-" + Path.GetRandomFileName());
            Directory.CreateDirectory(_dir);
            TesseraeCompiler.ResetFailures();
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch { }
            TesseraeCompiler.Configure(null, 0);
        }

        private NekoConfig ParseYaml(string yaml)
        {
            var path = Path.Combine(_dir, "neko.yml");
            File.WriteAllText(path, yaml);
            return ConfigParser.Parse(path);
        }

        [Test]
        public void FailOnErrorIsReadFromNekoYml()
        {
            var config = ParseYaml("tesserae:\n  version: 2026.12.75124\n  failOnError: true\n");
            Assert.That(config.Tesserae.Version, Is.EqualTo("2026.12.75124"));
            Assert.That(config.Tesserae.FailOnError, Is.True);
        }

        [Test]
        public void FailOnErrorIsUnsetByDefault()
        {
            var config = ParseYaml("branding:\n  title: Test\n");
            Assert.That(config.Tesserae.FailOnError, Is.Null);
        }

        [Test]
        public void SubProjectInheritsFailOnErrorAndVersion()
        {
            var parent = new NekoConfig { Tesserae = new TesseraeConfig { Version = "2026.12.75124", FailOnError = true } };
            var child = new NekoConfig();
            child.MergeWith(parent);

            Assert.That(child.Tesserae.Version, Is.EqualTo("2026.12.75124"));
            Assert.That(child.Tesserae.FailOnError, Is.True);
        }

        [Test]
        public void SubProjectCanTurnFailOnErrorOff()
        {
            var parent = new NekoConfig { Tesserae = new TesseraeConfig { FailOnError = true } };
            var child = new NekoConfig { Tesserae = new TesseraeConfig { FailOnError = false } };
            child.MergeWith(parent);

            Assert.That(child.Tesserae.FailOnError, Is.False);
        }

        [Test]
        public void ThrowIfSamplesFailedIsQuietWhenNothingFailed()
        {
            TesseraeCompiler.Configure(null, 0, failOnError: true);
            Assert.DoesNotThrow(TesseraeCompiler.ThrowIfSamplesFailed);
        }
    }
}
