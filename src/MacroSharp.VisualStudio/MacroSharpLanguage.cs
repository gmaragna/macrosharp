using System;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.TextManager.Interop;

namespace MacroSharp.VisualStudio
{
    /// <summary>Dichiara il linguaggio a Visual Studio, che così accetta i breakpoint nei file .mcs.
    /// Colori e IntelliSense arrivano dalla grammatica TextMate e dal server.</summary>
    [Guid("b1f3c1f5-5f5e-4b43-8b0e-6a5f5d0b7c22")]
    public sealed class MacroSharpLanguage : IVsLanguageInfo, IVsLanguageDebugInfo
    {
        public const string Name = "MacroSharp", Extension = ".mcs";

        /// <summary>Il programma compilato è C#: è il motore di debug C# a dover gestire i breakpoint.</summary>
        static readonly Guid CSharp = new Guid("3f5162f8-07c6-11d3-9053-00c04fa302a1");

        public int GetLanguageName(out string name) { name = Name; return VSConstants.S_OK; }
        public int GetFileExtensions(out string extensions) { extensions = Extension; return VSConstants.S_OK; }
        public int GetColorizer(IVsTextLines buffer, out IVsColorizer colorizer) { colorizer = null; return VSConstants.E_NOTIMPL; }
        public int GetCodeWindowManager(IVsCodeWindow window, out IVsCodeWindowManager manager) { manager = null; return VSConstants.E_NOTIMPL; }

        public int GetLanguageID(IVsTextBuffer buffer, int line, int col, out Guid language) { language = CSharp; return VSConstants.S_OK; }

        public int ValidateBreakpointLocation(IVsTextBuffer buffer, int line, int col, TextSpan[] span)
        {
            var lines = buffer as IVsTextLines;
            if (lines == null || lines.GetLengthOfLine(line, out int length) != VSConstants.S_OK || lines.GetLineText(line, 0, line, length, out string text) != VSConstants.S_OK) return VSConstants.E_FAIL;
            if (text.Trim().Length == 0) return VSConstants.E_FAIL;
            span[0] = new TextSpan { iStartLine = line, iEndLine = line, iStartIndex = length - text.TrimStart().Length, iEndIndex = text.TrimEnd().Length };
            return VSConstants.S_OK;
        }

        public int GetLocationOfName(string name, out string file, TextSpan[] span) { file = null; return VSConstants.E_NOTIMPL; }
        public int GetNameOfLocation(IVsTextBuffer buffer, int line, int col, out string name, out int offset) { name = null; offset = 0; return VSConstants.E_NOTIMPL; }
        public int GetProximityExpressions(IVsTextBuffer buffer, int line, int col, int count, out IVsEnumBSTR expressions) { expressions = null; return VSConstants.E_NOTIMPL; }
        public int IsMappedLocation(IVsTextBuffer buffer, int line, int col) => VSConstants.S_FALSE;
        public int ResolveName(string name, uint flags, out IVsEnumDebugName names) { names = null; return VSConstants.E_NOTIMPL; }
    }
}
