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
        try
        {
            var browserData = Path.Combine(AppContext.BaseDirectory, "DatiBrowser");
            Directory.CreateDirectory(browserData);
            var fixedRuntime = Path.Combine(AppContext.BaseDirectory, "WebView2Runtime");
            var browserExecutableFolder = Directory.Exists(fixedRuntime) ? fixedRuntime : null;
            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: browserExecutableFolder,
                userDataFolder: browserData);
            await browser.EnsureCoreWebView2Async(environment);
            browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            browser.CoreWebView2.Settings.AreDevToolsEnabled = false;
            browser.CoreWebView2.NavigationStarting += (_, args) =>
            {
                if (!args.Uri.StartsWith(startAddress, StringComparison.OrdinalIgnoreCase))
                    args.Cancel = true;
            };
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
            MessageBox.Show($"Avvio non riuscito: {ex.Message}", "Pallamano Referto",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }
}
