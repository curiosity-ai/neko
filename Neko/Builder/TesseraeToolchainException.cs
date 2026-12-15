using System;

namespace Neko.Builder
{
    /// <summary>
    /// The Transpose compiler for the site's Tesserae version cannot be found, downloaded or run.
    /// </summary>
    /// <remarks>
    /// Every other Tesserae compile failure is a problem with one sample, so it is rendered into
    /// the page as an error block and the rest of the site still builds. This one says nothing
    /// about any sample and applies to all of them, so it fails the build instead of publishing
    /// a page full of "Tesserae compilation failed" boxes.
    /// </remarks>
    public sealed class TesseraeToolchainException : Exception
    {
        public TesseraeToolchainException(string message) : base(message) { }
    }
}
