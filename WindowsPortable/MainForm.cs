using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Pallamano.WindowsPortable;

internal sealed class MainForm : Form
{
    private readonly WebView2 browser = new() { Dock = DockStyle.Fill };
    private readonly string startAddress;

    public MainForm(string startAddress)
    {
        this.startAddress = startAddress;
        Text = "Pallamano Referto";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1024, 700);
        Controls.Add(browser);
        Shown += OnShown;
    }

    private async void OnShown(object? sender, EventArgs e)
    {
        var stage = "inizializzazione";
        try
        {
            stage = "preparazione cartella WebView2";
            var browserData = Path.Combine(AppContext.BaseDirectory, "DatiBrowser");
            Directory.CreateDirectory(browserData);
            var fixedRuntime = Path.Combine(AppContext.BaseDirectory, "WebView2Runtime");
            var browserExecutableFolder = Directory.Exists(fixedRuntime) ? fixedRuntime : null;
            stage = $"creazione ambiente WebView2 (thread {Environment.CurrentManagedThreadId}, apartment {Thread.CurrentThread.GetApartmentState()}, runtime {browserExecutableFolder ?? "predefinito"})";
            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: browserExecutableFolder,
                userDataFolder: browserData);
            stage = $"inizializzazione controllo WebView2 (thread {Environment.CurrentManagedThreadId}, apartment {Thread.CurrentThread.GetApartmentState()})";
            await browser.EnsureCoreWebView2Async(environment);
            browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            browser.CoreWebView2.Settings.AreDevToolsEnabled = false;
            browser.CoreWebView2.NavigationStarting += (_, args) =>
            {
                if (!args.Uri.StartsWith(startAddress, StringComparison.OrdinalIgnoreCase))
                    args.Cancel = true;
            };
            browser.CoreWebView2.WebMessageReceived += (_, args) =>
            {
                if (string.Equals(args.TryGetWebMessageAsString(), "close", StringComparison.OrdinalIgnoreCase))
                    BeginInvoke(new Action(Close));
            };
            browser.CoreWebView2.NewWindowRequested += (_, args) =>
            {
                if (!args.Uri.StartsWith(startAddress, StringComparison.OrdinalIgnoreCase))
                { args.Handled = true; return; }
                args.Handled = true;
                _ = OpenLocalWindowAsync(environment, args.Uri);
            };
            stage = "apertura applicazione locale";
            browser.Source = new Uri(startAddress);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(
                "Il componente Microsoft Edge WebView2 Runtime non è disponibile su questo PC. " +
                "La distribuzione portatile includerà il runtime necessario.",
                "Pallamano Referto",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            Close();
        }
        catch (Exception ex)
        {
            var details = $"Fase: {stage}{Environment.NewLine}Thread: {Environment.CurrentManagedThreadId}{Environment.NewLine}Apartment: {Thread.CurrentThread.GetApartmentState()}{Environment.NewLine}{Environment.NewLine}{ex}";
            try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "avvio-pallamano.log"), details); } catch { }
            MessageBox.Show($"Avvio non riuscito durante: {stage}{Environment.NewLine}{ex.Message}{Environment.NewLine}{Environment.NewLine}Dettagli salvati in avvio-pallamano.log", "Pallamano Referto",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }
    private async Task OpenLocalWindowAsync(CoreWebView2Environment environment, string address)
    {
        var window = new Form { Text = "Referto Pallamano - Stampa", WindowState = FormWindowState.Maximized, MinimumSize = new Size(900, 650) };
        var view = new WebView2 { Dock = DockStyle.Fill };
        window.Controls.Add(view);
        window.Show(this);
        try
        {
            await view.EnsureCoreWebView2Async(environment);
            view.CoreWebView2.Settings.AreDevToolsEnabled = false;
            view.CoreWebView2.Settings.IsStatusBarEnabled = false;
            view.CoreWebView2.NavigationStarting += (_, args) =>
            { if (!args.Uri.StartsWith(startAddress, StringComparison.OrdinalIgnoreCase)) args.Cancel = true; };
            view.Source = new Uri(address);
        }
        catch (Exception ex)
        {
            window.Close();
            MessageBox.Show("Apertura del referto non riuscita: " + ex.Message, "Pallamano Referto", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
