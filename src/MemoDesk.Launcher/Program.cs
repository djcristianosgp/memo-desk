using System.Diagnostics;
using System.Windows.Forms;
using MemoDesk.Infrastructure.Paths;
using MemoDesk.Updater;
using Microsoft.Extensions.Logging.Abstractions;

namespace MemoDesk.Launcher;

internal static class Program
{
    private const string AppExeName = "MemoDesk.App.exe";
    private const int StartupCrashWindowMs = 8000;

    [STAThread]
    private static async Task<int> Main(string[] args)
    {
        var baseDir = AppContext.BaseDirectory;
        var appPath = Path.Combine(baseDir, AppExeName);
        if (!File.Exists(appPath))
        {
            MessageBox.Show(
                $"Executável principal não encontrado:\n{appPath}",
                "MemoDesk Launcher",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return 1;
        }

        // Modo silencioso para verificação agendada em segundo plano (--check-update)
        if (args.Contains("--check-update", StringComparer.OrdinalIgnoreCase))
        {
            return await TryApplyUpdateAsync(silent: true, appPath, args: Array.Empty<string>(), relaunch: false);
        }

        // Inicia o MemoDesk.App.exe normalmente repassando os argumentos (ex.: --minimized)
        var psi = new ProcessStartInfo(appPath)
        {
            WorkingDirectory = baseDir,
            UseShellExecute = false
        };
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);

        using var proc = Process.Start(psi);
        if (proc is null)
            return 1;

        // Observa apenas os primeiros segundos de inicialização.
        // Se o app continuar rodando normalmente, o Launcher encerra sem consumir RAM.
        using var cts = new CancellationTokenSource(StartupCrashWindowMs);
        try
        {
            await proc.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            return 0;
        }

        if (proc.ExitCode == 0)
            return 0;

        // O app principal falhou logo ao iniciar: tenta recuperar via GitHub Releases.
        return await TryApplyUpdateAsync(silent: false, appPath, args, relaunch: true);
    }

    private static async Task<int> TryApplyUpdateAsync(bool silent, string appPath, string[] args, bool relaunch)
    {
        try
        {
            var paths = new LocalAppPaths();
            var updater = new GitHubUpdateService(paths, NullLogger<GitHubUpdateService>.Instance);
            var result = await updater.CheckForUpdatesAsync();
            if (!result.UpdateAvailable)
                return silent ? 0 : 1;

            if (!silent)
            {
                var answer = MessageBox.Show(
                    $"O MemoDesk encontrou um erro ao iniciar, mas a nova versão v{result.LatestVersion} já está disponível no GitHub.\n\n" +
                    "Deseja baixar e instalar a atualização agora para corrigir o problema?",
                    "Recuperação Automática — MemoDesk",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);

                if (answer != DialogResult.Yes)
                    return 1;
            }

            var installerPath = await updater.DownloadAndVerifyInstallerAsync(result);
            var installPsi = new ProcessStartInfo(installerPath)
            {
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART",
                UseShellExecute = true
            };
            using var installerProc = Process.Start(installPsi);
            if (installerProc is not null)
                await installerProc.WaitForExitAsync();

            if (relaunch && File.Exists(appPath))
            {
                var relaunchPsi = new ProcessStartInfo(appPath)
                {
                    WorkingDirectory = Path.GetDirectoryName(appPath) ?? Environment.CurrentDirectory,
                    UseShellExecute = false
                };
                foreach (var arg in args)
                    relaunchPsi.ArgumentList.Add(arg);
                Process.Start(relaunchPsi);
            }

            return 0;
        }
        catch (Exception ex)
        {
            if (!silent)
            {
                MessageBox.Show(
                    $"Não foi possível aplicar a atualização de recuperação:\n{ex.Message}",
                    "Recuperação Automática — MemoDesk",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            return 1;
        }
    }
}
