using System;

namespace Neko.Builder
{
    /// <summary>
    /// Raised when <c>tesserae.failOnError</c> is on and the build cannot produce the
    /// live <c>tesserae</c> samples: a sample does not compile, or the pinned
    /// <c>tesserae.version</c> cannot be restored from NuGet.
    /// </summary>
    /// <remarks>
    /// With the setting off, both cases are rendered into the page as an error box
    /// and the build succeeds. With it on, the build fails, so a broken sample is
    /// never published.
    /// </remarks>
    public sealed class TesseraeSamplesFailedException : Exception
    {
        public TesseraeSamplesFailedException(string message) : base(message) { }
    }
}
