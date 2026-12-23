using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.LanguageServer.Client;
using Microsoft.VisualStudio.Threading;
using Microsoft.VisualStudio.Utilities;

namespace MacroSharp.VisualStudio
{
    public static class MacroSharpContent
    {
#pragma warning disable CS0649 // Valorizzati da MEF
        [Export, Name(MacroSharpLanguage.Name), BaseDefinition(CodeRemoteContentDefinition.CodeRemoteContentTypeName)]
        internal static ContentTypeDefinition Type;

        [Export, FileExtension(MacroSharpLanguage.Extension), ContentType(MacroSharpLanguage.Name)]
        internal static FileExtensionToContentTypeDefinition Extension;
#pragma warning restore CS0649
    }

    /// <summary>Avvia il server di linguaggio e lo collega all'editor.</summary>
    [ContentType(MacroSharpLanguage.Name)]
    [Export(typeof(ILanguageClient))]
    public sealed class MacroSharpClient : ILanguageClient
    {
        public string Name => "Macro#";
        public IEnumerable<string> ConfigurationSections => null;
        public object InitializationOptions => null;
        public IEnumerable<string> FilesToWatch => null;
        public bool ShowNotificationOnInitializeFailed => true;

        public event AsyncEventHandler<EventArgs> StartAsync;
#pragma warning disable CS0067 // Richiesto dall'interfaccia
        public event AsyncEventHandler<EventArgs> StopAsync;
#pragma warning restore CS0067

        public Task<Connection> ActivateAsync(CancellationToken token)
        {
            var folder = MacroSharpPackage.Folder;
            var process = Process.Start(new ProcessStartInfo("dotnet", $"\"{Path.Combine(folder, "server", "msls.dll")}\" \"{Path.Combine(folder, "sdk")}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            });
            process.ErrorDataReceived += (s, e) => { if (e.Data != null) Trace.WriteLine("Macro#: " + e.Data); };
            process.BeginErrorReadLine();
            return Task.FromResult(new Connection(process.StandardOutput.BaseStream, process.StandardInput.BaseStream));
        }

        public Task OnLoadedAsync() => StartAsync.InvokeAsync(this, EventArgs.Empty);
        public Task OnServerInitializedAsync() => Task.CompletedTask;

        public Task<InitializationFailureContext> OnServerInitializeFailedAsync(ILanguageClientInitializationInfo state) =>
            Task.FromResult(new InitializationFailureContext { FailureMessage = "Il server di Macro# non si è avviato. Serve .NET 10. " + state.InitializationException?.Message });
    }
}
