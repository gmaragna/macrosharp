using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace MacroSharp.VisualStudio
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [Guid("6f0a4f0e-52a5-4c0b-9b53-0c6f1b0c8a11")]
    [ProvideAutoLoad(VSConstants.UICONTEXT.ShellInitialized_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideService(typeof(MacroSharpLanguage), IsAsyncQueryable = true)]
    [ProvideLanguageService(typeof(MacroSharpLanguage), MacroSharpLanguage.Name, 0, DefaultToInsertSpaces = true)]
    [ProvideLanguageExtension(typeof(MacroSharpLanguage), MacroSharpLanguage.Extension)]
    public sealed class MacroSharpPackage : AsyncPackage
    {
        public static readonly string Folder = Path.GetDirectoryName(typeof(MacroSharpPackage).Assembly.Location);

        /// <summary>I progetti cercano l'SDK qui: la cartella dell'estensione cambia nome a ogni aggiornamento.</summary>
        static readonly string SdkHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".macrosharp", "sdk");

        protected override async Task InitializeAsync(CancellationToken cancel, IProgress<ServiceProgressData> progress)
        {
            AddService(typeof(MacroSharpLanguage), (c, t, s) => Task.FromResult<object>(new MacroSharpLanguage()), true);
            await Task.Run(() => CopySdk(Path.Combine(Folder, "sdk"), SdkHome), cancel);
        }

        static void CopySdk(string from, string to)
        {
            try
            {
                foreach (var source in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(to, source.Substring(from.Length + 1));
                    if (Same(source, target)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(source, target, true);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Un file è in uso da una compilazione: si riprova al prossimo avvio.
                ActivityLog.TryLogWarning("Macro#", "SDK non aggiornato in " + to + ": " + e.Message);
            }
        }

        static bool Same(string a, string b)
        {
            var target = new FileInfo(b);
            return target.Exists && target.Length == new FileInfo(a).Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
        }
    }
}
