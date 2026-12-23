using System;
using System.ComponentModel.Composition;
using System.IO;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.OLE.Interop;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.TextManager.Interop;
using Microsoft.VisualStudio.Utilities;

namespace MacroSharp.VisualStudio
{
    [Export(typeof(IVsTextViewCreationListener)), ContentType(MacroSharpLanguage.Name), TextViewRole(PredefinedTextViewRoles.Editable)]
    public sealed class HelpOnF1 : IVsTextViewCreationListener
    {
        [Import] internal IVsEditorAdaptersFactoryService Adapters = null;

        public void VsTextViewCreated(IVsTextView view)
        {
            var filter = new Filter(Adapters.GetWpfTextView(view));
            if (ErrorHandler.Succeeded(view.AddCommandFilter(filter, out var next))) filter.Next = next;
        }

        /// <summary>Intercetta F1 e apre la guida sulla parola sotto il cursore.</summary>
        sealed class Filter : IOleCommandTarget
        {
            readonly IWpfTextView _view;
            internal IOleCommandTarget Next;

            internal Filter(IWpfTextView view) => _view = view;

            static bool IsF1(ref Guid group, uint id) => group == VSConstants.GUID_VSStandardCommandSet97 && id == (uint)VSConstants.VSStd97CmdID.F1Help;

            public int QueryStatus(ref Guid group, uint count, OLECMD[] cmds, IntPtr text)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (count == 1 && IsF1(ref group, cmds[0].cmdID))
                {
                    cmds[0].cmdf = (uint)(OLECMDF.OLECMDF_SUPPORTED | OLECMDF.OLECMDF_ENABLED);
                    return VSConstants.S_OK;
                }
                return Next.QueryStatus(ref group, count, cmds, text);
            }

            public int Exec(ref Guid group, uint id, uint option, IntPtr input, IntPtr output)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (!IsF1(ref group, id)) return Next.Exec(ref group, id, option, input, output);
                var url = new Uri(Path.Combine(MacroSharpPackage.Folder, "guida.html")).AbsoluteUri + "#" + Word();
                var browser = (IVsWebBrowsingService)Package.GetGlobalService(typeof(SVsWebBrowsingService));
                return browser.Navigate(url, 0, out _);
            }

            string Word()
            {
                var caret = _view.Caret.Position.BufferPosition;
                var line = caret.GetContainingLine();
                var text = line.GetText();
                int start = caret - line.Start, end = start;
                while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_')) start--;
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_')) end++;
                return text.Substring(start, end - start);
            }
        }
    }
}
