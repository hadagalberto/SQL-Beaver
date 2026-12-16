using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SqlBeaver.Installer
{
    /// <summary>
    /// Instalador standalone do SQL Beaver para SSMS 22+. Sem repositório: baixa o .vsix mais
    /// recente da release do GitHub e instala pelo VSIXInstaller.exe OFICIAL (registro robusto em
    /// qualquer máquina, ao contrário de extrair a pasta na mão). A configuração do usuário
    /// (%LOCALAPPDATA%\SqlBeaver) só é apagada quando solicitado e após backup. Sem elevação.
    /// Grava um log em %TEMP%\SqlBeaver-Setup.log para diagnóstico.
    /// </summary>
    internal static class Program
    {
        private const string Repo = "hadagalberto/SQL-Beaver";
        private const string ReleaseApi = "https://api.github.com/repos/" + Repo + "/releases/latest";
        private const string ExtensionId = "SqlBeaver.E7F4C9D2-3B61-4A8E-9C57-D2A41B6F8E03";

        // Extensão só roda no SSMS 22+ (manifest InstallationTarget [22.0,)).
        private const int MinSsmsMajor = 22;

        private static string LocalAppData =>
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        private static StreamWriter _log;
        private static string _logPath;

        private static int Main(string[] args)
        {
            try
            {
                return Run(args, !Console.IsInputRedirected && !Console.IsOutputRedirected, Install, Err, Pause);
            }
            finally
            {
                try { _log?.Flush(); _log?.Dispose(); } catch { }
            }
        }

        internal static int Run(string[] args, bool interactive, Func<bool?, int> install,
            Action<string> error, Action pause)
        {
            bool? purge = null;
            foreach (string arg in args)
            {
                bool requested;
                switch (arg.ToLowerInvariant())
                {
                    case "--purge": case "/purge": case "-p": requested = true; break;
                    case "--keep": case "/keep": requested = false; break;
                    default:
                        error("Argumento desconhecido: " + arg + ". Uso: SqlBeaver-Setup.exe [--keep | --purge]");
                        return 5;
                }
                if (purge.HasValue && purge.Value != requested)
                {
                    error("Use apenas uma opção: --keep ou --purge.");
                    return 5;
                }
                purge = requested;
            }

            int code;
            try
            {
                code = install(purge ?? (interactive ? (bool?)null : false));
            }
            catch (Exception ex)
            {
                string logLocation = _logPath == null ? "" : " Veja o log: " + _logPath;
                error("Falha na instalação: " + ex.Message + logLocation);
                if (!(ex is InvalidOperationException || ex is IOException || ex is UnauthorizedAccessException))
                    ToLog("[detalhes] ", ex.ToString());
                code = 99;
            }

            if (interactive && !purge.HasValue) pause();
            return code;
        }

        private static int Install(bool? purgeOption)
        {
            InitLog();
            TemporaryVsix download = null;
            try
            {
                Console.Title = "SQL Beaver — Instalador";
                Head("SQL Beaver — Instalador");

                Info("Instala/atualiza a extensão no SSMS 22+.");
                Info("Log detalhado: " + _logPath + "\n");

                if (SsmsRunning())
                {
                    Err("O SSMS está aberto. Feche-o e rode o instalador de novo.");
                    return 1;
                }

                List<string> ideDirs = FindIdeDirs();
                if (ideDirs.Count == 0)
                {
                    Err("Não encontrei o SSMS 22+ (Ssms.exe) neste PC. Instale o SSMS 22 primeiro.");
                    return 2;
                }
                Info("SSMS 22+ encontrado em: " + string.Join(" ; ", ideDirs));

                string vsixInstaller = FindVsixInstaller(ideDirs);
                if (vsixInstaller == null)
                {
                    Err("VSIXInstaller.exe não encontrado ao lado do Ssms.exe. Instalação abortada.");
                    return 3;
                }
                Info("VSIXInstaller: " + vsixInstaller);

                // Download before changing either the installed extension or the user's data.
                Info("Baixando a versão mais recente do GitHub…");
                download = new TemporaryVsix(Path.GetTempPath());
                string vsix = download.FilePath;
                using (var client = CreateReleaseClient())
                    DownloadLatestVsix(client, vsix).GetAwaiter().GetResult();
                Ok("Baixado: " + Path.GetFileName(vsix));

                string cfg = Path.Combine(LocalAppData, "SqlBeaver");
                bool hasCfg = Directory.Exists(cfg);
                bool purge = hasCfg && (purgeOption ?? AskYesNo("Apagar as configurações salvas (chaves de IA, ambientes, snippets, histórico, sessões)?"));
                if (hasCfg)
                {
                    string backupPath = cfg + ".bak-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    if (!ApplyConfigurationPolicy(cfg, backupPath, purge, Info, Warn, Err))
                    {
                        return 6;
                    }
                }

                // Desinstalar versão antiga (best-effort; ignora se não instalada).
                Info("Removendo versão antiga (se houver)…");
                int un = RunVsix(vsixInstaller, "/quiet /uninstall:" + ExtensionId, 300);
                Info("  VSIXInstaller /uninstall exit=" + un + (un == 0 ? " (removida)" : " (nada a remover ou já ausente)"));

                // Instalar a nova — /quiet primeiro, com fallback de UI no modo interativo.
                Info("Instalando…");
                int inst = InstallPackage(vsix, !purgeOption.HasValue,
                    arguments => RunVsix(vsixInstaller, arguments, 600), Warn);
                if (inst != 0 && inst != 1001)
                {
                    Err(VsixFailure(inst) + " Veja o log: " + _logPath);
                    return 4;
                }
                Ok("Extensão instalada (VSIXInstaller exit=" + inst + ").");

                // Limpar cache MEF + registrar (headless).
                int mef = ClearMefCaches();
                Info("Cache MEF limpo em " + mef + " instância(s).");
                Info("Registrando no SSMS (headless, ~30s)…");
                MergeShellConfig(ideDirs);

                // Verificação.
                int copies = CountInstalledDlls(out string where);
                if (copies >= 1)
                    Ok($"Verificado: {copies} cópia(s) instalada(s). Ex.: {where}");
                else
                    Warn("Não localizei o SqlBeaver.dll após instalar — pode ter ido para uma pasta protegida. Veja o log.");

                Info("");
                Ok("Instalação concluída. Abra o SSMS (a 1ª abertura é mais lenta — reconstrói o cache).");
                Info("Se o menu 'Tools > SQL Beaver' não aparecer na 1ª vez, feche e abra o SSMS de novo.");
                return 0;
            }
            finally
            {
                try { download?.Dispose(); }
                catch (IOException ex) { Warn("Não consegui remover o download temporário (" + ex.Message + ")."); }
                catch (UnauthorizedAccessException ex) { Warn("Não consegui remover o download temporário (" + ex.Message + ")."); }
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Descoberta
        // ─────────────────────────────────────────────────────────────────────

        private static int SsmsMajorFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0;
            Match m = Regex.Match(path, @"Management Studio\s+(\d+)", RegexOptions.IgnoreCase);
            if (m.Success && int.TryParse(m.Groups[1].Value, out int v)) return v;
            m = Regex.Match(Path.GetFileName(path), @"^(\d+)\.\d+_");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int v2)) return v2;
            return 0;
        }

        private static List<string> FindLocalRoots()
        {
            var roots = new List<string>();
            string baseDir = Path.Combine(LocalAppData, "Microsoft", "SSMS");
            if (!Directory.Exists(baseDir)) return roots;
            foreach (string d in Directory.GetDirectories(baseDir))
                if (SsmsMajorFromPath(d) >= MinSsmsMajor)
                    roots.Add(d);
            return roots;
        }

        private static List<string> FindIdeDirs()
        {
            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string pf in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            })
            {
                if (string.IsNullOrEmpty(pf) || !Directory.Exists(pf)) continue;
                foreach (string root in SafeGlobDirs(pf, "Microsoft SQL Server Management Studio*"))
                {
                    if (SsmsMajorFromPath(root) < MinSsmsMajor) continue;
                    foreach (string exe in SafeFindFiles(root, "Ssms.exe"))
                        dirs.Add(Path.GetDirectoryName(exe));
                }
            }

            foreach (string sub in new[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Ssms.exe",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\Ssms.exe",
            })
            {
                try
                {
                    using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(sub))
                    {
                        string exe = key?.GetValue(null) as string;
                        if (!string.IsNullOrEmpty(exe) && File.Exists(exe) && SsmsMajorFromPath(exe) >= MinSsmsMajor)
                            dirs.Add(Path.GetDirectoryName(exe));
                    }
                }
                catch { }
            }

            return dirs.ToList();
        }

        private static string FindVsixInstaller(List<string> ideDirs)
        {
            foreach (string dir in ideDirs)
            {
                string p = Path.Combine(dir, "VSIXInstaller.exe");
                if (File.Exists(p)) return p;
            }
            // Fallback: procura sob a raiz de cada instalação do SSMS.
            foreach (string dir in ideDirs)
            {
                try
                {
                    string root = Directory.GetParent(dir)?.Parent?.FullName; // ...\Common7\IDE -> ...\
                    if (root == null) continue;
                    string found = SafeFindFiles(root, "VSIXInstaller.exe").FirstOrDefault();
                    if (found != null) return found;
                }
                catch { }
            }
            return null;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Download da release
        // ─────────────────────────────────────────────────────────────────────

        private static HttpClient CreateReleaseClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(2),
                MaxResponseContentBufferSize = 64 * 1024 * 1024,
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SqlBeaver-Installer");
            return client;
        }

        internal static async Task DownloadLatestVsix(HttpClient client, string destination)
        {
            try
            {
                Uri url;
                using (var request = new HttpRequestMessage(HttpMethod.Get, ReleaseApi))
                {
                    request.Headers.Accept.ParseAdd("application/vnd.github+json");
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        CheckDownloadStatus(response, "consultar a última release");
                        url = ReleaseAsset.FindVsix(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Repo);
                    }
                }

                if (url == null)
                    throw new InvalidOperationException("A versão mais recente não tem um VSIX válido. Confira os anexos na página de releases do SQL Beaver.");

                using (var response = await client.GetAsync(url).ConfigureAwait(false))
                {
                    CheckDownloadStatus(response, "baixar o VSIX");
                    using (var file = File.Create(destination))
                    {
                        if (response.Content != null)
                            await response.Content.CopyToAsync(file).ConfigureAwait(false);
                        if (file.Length == 0)
                            throw new InvalidOperationException("O VSIX baixado está vazio. Tente novamente ou baixe o VSIX manualmente.");
                    }
                }
            }
            catch (OperationCanceledException ex)
            {
                throw new InvalidOperationException("O download do GitHub excedeu o tempo limite. Verifique sua conexão e tente novamente.", ex);
            }
            catch (HttpRequestException ex)
            {
                throw new InvalidOperationException("Não foi possível acessar o GitHub ou receber o arquivo da release. Verifique sua conexão ou baixe o VSIX manualmente.", ex);
            }
            catch (SerializationException ex)
            {
                throw new InvalidOperationException("O GitHub retornou uma resposta de release inválida. Tente novamente ou baixe o VSIX manualmente.", ex);
            }
        }

        private static void CheckDownloadStatus(HttpResponseMessage response, string operation)
        {
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Não foi possível {operation} no GitHub (HTTP {(int)response.StatusCode}). Tente novamente ou baixe o VSIX manualmente.");
        }

        internal static string VsixFailure(int code)
        {
            switch (code)
            {
                case -2: return "VSIXInstaller excedeu o tempo limite de 10 minutos.";
                case -1:
                case -3: return "Não foi possível iniciar o VSIXInstaller.";
                default: return "VSIXInstaller retornou código " + code + ".";
            }
        }

        internal static int InstallPackage(string vsix, bool interactive, Func<string, int> run, Action<string> warn)
        {
            string package = "\"" + vsix + "\"";
            int result = run("/quiet " + package);
            if (result == 0 || result == 1001 || !interactive)
                return result;

            warn("Instalação silenciosa falhou. " + VsixFailure(result) + " Abrindo o instalador com interface…");
            return run(package);
        }

        // ─────────────────────────────────────────────────────────────────────
        // VSIXInstaller / MEF / merge / verificação
        // ─────────────────────────────────────────────────────────────────────

        private static int RunVsix(string installerExe, string args, int timeoutSec)
        {
            try
            {
                var psi = new ProcessStartInfo(installerExe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return -1;
                    if (!p.WaitForExit(timeoutSec * 1000)) { try { p.Kill(); } catch { } return -2; }
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Warn("VSIXInstaller falhou ao executar (" + ex.Message + ").");
                return -3;
            }
        }

        private static int ClearMefCaches()
        {
            int n = 0;
            foreach (string root in FindLocalRoots())
            {
                string mef = Path.Combine(root, "ComponentModelCache");
                try { if (Directory.Exists(mef)) { Directory.Delete(mef, recursive: true); n++; } }
                catch { }
            }
            return n;
        }

        private static void MergeShellConfig(List<string> ideDirs)
        {
            foreach (string dir in ideDirs)
            {
                string exe = Path.Combine(dir, "Ssms.exe");
                if (!File.Exists(exe)) continue;
                try
                {
                    var psi = new ProcessStartInfo(exe, "/updateconfiguration")
                    {
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                    };
                    using (Process p = Process.Start(psi))
                    {
                        if (p != null && !p.WaitForExit(120000)) { try { p.Kill(); } catch { } }
                    }
                }
                catch (Exception ex) { Warn("Não consegui pré-mesclar em " + dir + " (" + ex.Message + ") — o SSMS mescla na 1ª abertura."); }
            }
        }

        private static int CountInstalledDlls(out string firstDir)
        {
            firstDir = null;
            int count = 0;
            foreach (string root in FindLocalRoots())
            {
                string ext = Path.Combine(root, "Extensions");
                if (!Directory.Exists(ext)) continue;
                foreach (string dll in SafeFindFiles(ext, "SqlBeaver.dll"))
                {
                    count++;
                    if (firstDir == null) firstDir = Path.GetDirectoryName(dll);
                }
            }
            return count;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>Pergunta s/N no console (padrão NÃO). Sem console interativo, devolve false.</summary>
        private static bool AskYesNo(string question)
        {
            try
            {
                if (Console.IsInputRedirected) return false;
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.Write(question + " [s/N]: ");
                Console.ResetColor();
                string line = Console.ReadLine();
                string t = (line ?? string.Empty).Trim();
                bool yes = t.Equals("s", StringComparison.OrdinalIgnoreCase)
                        || t.Equals("sim", StringComparison.OrdinalIgnoreCase)
                        || t.Equals("y", StringComparison.OrdinalIgnoreCase)
                        || t.Equals("yes", StringComparison.OrdinalIgnoreCase);
                ToLog("", question + " -> " + (yes ? "SIM (apagar)" : "NÃO (preservar)"));
                return yes;
            }
            catch { return false; }
        }

        private static bool SsmsRunning()
        {
            try { return Process.GetProcessesByName("Ssms").Length > 0; }
            catch { return false; }
        }

        private static IEnumerable<string> SafeGlobDirs(string parent, string pattern)
        {
            try { return Directory.GetDirectories(parent, pattern); }
            catch { return Array.Empty<string>(); }
        }

        private static IEnumerable<string> SafeFindFiles(string root, string fileName)
        {
            try { return Directory.GetFiles(root, fileName, SearchOption.AllDirectories); }
            catch { return Array.Empty<string>(); }
        }

        internal static bool ApplyConfigurationPolicy(string config, string backup, bool purge,
            Action<string> info, Action<string> warn, Action<string> error)
        {
            try
            {
                CopyDir(config, backup);
                info("Configuração salva em backup: " + backup);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                string message = "Falha no backup da configuração. Os dados foram preservados. " + ex.Message;
                if (purge) error(message);
                else warn(message);
                return !purge;
            }

            if (!purge) return true;

            try
            {
                Directory.Delete(config, recursive: true);
                info("Configurações apagadas. Backup em: " + backup);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                error("Não foi possível apagar toda a configuração. Backup em: " + backup + ". " + ex.Message);
                return false;
            }
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string dir in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(dir.Replace(src, dst));
            foreach (string file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                File.Copy(file, file.Replace(src, dst), overwrite: true);
        }

        private static void InitLog()
        {
            try
            {
                _logPath = Path.Combine(Path.GetTempPath(), "SqlBeaver-Setup.log");
                _log = new StreamWriter(_logPath, append: false, encoding: Encoding.UTF8) { AutoFlush = true };
                _log.WriteLine("SQL Beaver Installer — " + DateTime.Now.ToString("o"));
            }
            catch { _log = null; }
        }

        private static void ToLog(string tag, string s)
        {
            try { _log?.WriteLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + tag + s); } catch { }
        }

        private static void Head(string s)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("\n" + s + "\n" + new string('=', s.Length));
            Console.ResetColor();
            ToLog("", s);
        }

        private static void Info(string s) { Console.WriteLine(s); ToLog("", s); }
        private static void Ok(string s)   { Color(ConsoleColor.Green, "[ok] " + s); ToLog("[ok] ", s); }
        private static void Warn(string s) { Color(ConsoleColor.Yellow, "[aviso] " + s); ToLog("[aviso] ", s); }
        private static void Err(string s)  { Console.Error.WriteLine("[erro] " + s); ToLog("[erro] ", s); }

        private static void Color(ConsoleColor c, string s)
        {
            Console.ForegroundColor = c;
            Console.WriteLine(s);
            Console.ResetColor();
        }

        private static void Pause()
        {
            Console.WriteLine("\nPressione qualquer tecla para sair…");
            try { Console.ReadKey(true); } catch { }
        }
    }
}
