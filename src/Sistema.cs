using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace OmniTune
{
    public class DiscoInfo { public string Letra, Nome; public long Total, Livre; public bool DoWindows; public double Uso { get { return 100.0 * (Total - Livre) / Math.Max(1, Total); } } }

    public class ResumoPc { public string Processador = "", Memoria = "", Video = "", Placa = ""; public List<string> DiscosRuins = new List<string>(); }

    public class Aviso { public int Pontos; public string Texto, Dica, Area; }

    // Informações do PC, memória e execução de programas do Windows
    public static class Sistema
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint Tam, Carga; public ulong Total, Livre, A, B, C, D, E; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long ocioso, out long nucleo, out long usuario);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int a, bool b, int p);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int c, ref int i, int t);
        [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr p, int a, out IntPtr t);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string s, string n, out long l);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PRIVILEGIO { public int Quantos; public long Luid; public int Estado; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr t, bool d, ref PRIVILEGIO n, int s, IntPtr a, IntPtr r);

        // ---- ao vivo
        static long ocioso0, total0;
        public static double UsoCpu()
        {
            long o, n, u;
            if (!GetSystemTimes(out o, out n, out u)) return 0;
            long total = n + u, dt = total - total0, dO = o - ocioso0;   // o tempo do núcleo já inclui o ocioso
            bool primeira = total0 == 0;
            total0 = total; ocioso0 = o;
            return primeira || dt <= 0 ? 0 : Math.Max(0, Math.Min(100, 100.0 * (dt - dO) / dt));
        }

        public static void Memoria(out double total, out double livre)
        {
            var m = new MEMORYSTATUSEX(); m.Tam = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            GlobalMemoryStatusEx(ref m);
            total = m.Total; livre = m.Livre;
        }

        public static TimeSpan Ligado { get { return TimeSpan.FromMilliseconds(GetTickCount64()); } }

        public static string Duracao(TimeSpan d)
        {
            if (d.Days > 0) return d.Days + (d.Days == 1 ? " dia e " : " dias e ") + d.Hours + " h";
            return d.Hours > 0 ? d.Hours + " h " + d.Minutes + " min" : d.Minutes + " min";
        }

        public static List<DiscoInfo> Discos()
        {
            var l = new List<DiscoInfo>();
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    l.Add(new DiscoInfo { Letra = d.Name.TrimEnd('\\'), Nome = d.VolumeLabel, Total = d.TotalSize, Livre = d.AvailableFreeSpace, DoWindows = string.Equals(d.Name, Locais.Disco, StringComparison.OrdinalIgnoreCase) });
                }
                catch { }   // disco que sumiu no meio da leitura
            return l.OrderByDescending(x => x.DoWindows).ToList();
        }

        // ---- fichas (WMI, demora um pouco: chamar fora da interface)
        static List<Dictionary<string, object>> Wmi(string escopo, string consulta)
        {
            var l = new List<Dictionary<string, object>>();
            try
            {
                using (var b = new ManagementObjectSearcher(escopo, consulta))
                using (var r = b.Get())
                    foreach (ManagementObject o in r)
                        using (o) l.Add(o.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => p.Value));
            }
            catch (Exception ex) { App.Log("WMI " + consulta + ": " + ex.Message); }
            return l;
        }
        static string Txt(Dictionary<string, object> d, string c) { return (Convert.ToString(d[c]) ?? "").Trim(); }

        public static ResumoPc Resumo()
        {
            var r = new ResumoPc();
            r.Processador = string.Join(" + ", Wmi(@"root\cimv2", "SELECT Name,NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor")
                .Select(c => Txt(c, "Name") + " · " + Txt(c, "NumberOfCores") + " núcleos, " + Txt(c, "NumberOfLogicalProcessors") + " threads"));
            var pentes = Wmi(@"root\cimv2", "SELECT Capacity,ConfiguredClockSpeed,SMBIOSMemoryType FROM Win32_PhysicalMemory");
            if (pentes.Count > 0)
            {
                string tipo = "";
                switch (Txt(pentes[0], "SMBIOSMemoryType")) { case "24": tipo = " DDR3"; break; case "26": tipo = " DDR4"; break; case "34": tipo = " DDR5"; break; }
                var vel = Txt(pentes[0], "ConfiguredClockSpeed");
                r.Memoria = Ui.Tamanho(pentes.Sum(p => Convert.ToDouble(p["Capacity"] ?? 0))).Replace(",0 ", " ") + tipo + " · " + pentes.Count + (pentes.Count == 1 ? " pente" : " pentes") + (vel == "" || vel == "0" ? "" : " a " + vel + " MHz");
            }
            // Placas de vídeo de verdade primeiro; telas virtuais (acesso remoto) ficam de fora
            var video = Wmi(@"root\cimv2", "SELECT Name,PNPDeviceID FROM Win32_VideoController");
            var reais = video.Where(v => Txt(v, "PNPDeviceID").StartsWith("PCI", StringComparison.OrdinalIgnoreCase)).ToList();
            r.Video = string.Join(" + ", (reais.Count > 0 ? reais : video).Select(v => Txt(v, "Name")));
            r.Placa = string.Join("", Wmi(@"root\cimv2", "SELECT Manufacturer,Product FROM Win32_BaseBoard").Take(1).Select(p => Txt(p, "Manufacturer") + " " + Txt(p, "Product")));
            r.DiscosRuins = Wmi(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName,HealthStatus FROM MSFT_PhysicalDisk")
                .Where(d => Txt(d, "HealthStatus") == "1" || Txt(d, "HealthStatus") == "2").Select(d => Txt(d, "FriendlyName")).ToList();
            return r;
        }

        // ---- nota de saúde: começa em 100 e cada problema tira pontos, sempre dizendo o que fazer
        public static List<Aviso> Avisos(ResumoPc r, List<DiscoInfo> discos, double ramUso, TimeSpan ligado)
        {
            var l = new List<Aviso>();
            foreach (var n in r.DiscosRuins) l.Add(new Aviso { Pontos = 40, Texto = "O disco " + n + " está com sinais de defeito", Dica = "Faça uma cópia dos seus arquivos o quanto antes.", Area = "" });
            foreach (var d in discos)
            {
                double livre = 100 - d.Uso;
                if (d.DoWindows && livre < 15)
                    l.Add(new Aviso { Pontos = livre < 8 ? 30 : 15, Texto = "Pouco espaço no " + d.Letra + " (" + Ui.Tamanho(d.Livre) + " livres)", Dica = "O Windows fica lento com o disco cheio. Comece pela Limpeza.", Area = "limpeza" });
                else if (!d.DoWindows && livre < 5)
                    l.Add(new Aviso { Pontos = 5, Texto = "O disco " + d.Letra + " está quase cheio (" + Ui.Tamanho(d.Livre) + " livres)", Dica = "Veja o que pode sair dele.", Area = "disco" });
            }
            if (ramUso >= 85) l.Add(new Aviso { Pontos = 15, Texto = "Memória quase cheia (" + ramUso.ToString("0") + "% em uso)", Dica = "Feche programas que não está usando ou use Liberar RAM.", Area = "" });
            if (ligado.TotalDays >= 7) l.Add(new Aviso { Pontos = 10, Texto = "Ligado há " + Duracao(ligado), Dica = "Reinicie o PC para renovar a memória e terminar atualizações.", Area = "" });
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
                    if (k != null) l.Add(new Aviso { Pontos = 10, Texto = "Há atualização esperando o PC reiniciar", Dica = "Reinicie quando puder.", Area = "" });
            }
            catch { }
            return l.OrderByDescending(a => a.Pontos).ToList();
        }

        // ---- liberar RAM: tira da memória o que os programas abertos não estão usando agora e esvazia o cache em espera.
        // Nenhum programa é fechado. Devolve quantos bytes ficaram livres.
        public static long LiberarRam()
        {
            double total, antes, depois;
            Memoria(out total, out antes);
            if (App.Simular) return 0;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (p.Id <= 4) continue;
                    var h = OpenProcess(0x0500, false, p.Id);
                    if (h == IntPtr.Zero) continue;   // processos protegidos do Windows recusam, e tudo bem
                    EmptyWorkingSet(h);
                    CloseHandle(h);
                }
            if (Privilegio("SeProfileSingleProcessPrivilege")) { int c = 4; NtSetSystemInformation(80, ref c, 4); }   // 4 = esvaziar a lista em espera
            Thread.Sleep(600);
            Memoria(out total, out depois);
            return (long)Math.Max(0, depois - antes);
        }

        static bool Privilegio(string nome)
        {
            IntPtr t;
            if (!OpenProcessToken(GetCurrentProcess(), 0x28, out t)) return false;
            try
            {
                var p = new PRIVILEGIO { Quantos = 1, Estado = 2 };
                return LookupPrivilegeValue(null, nome, out p.Luid) && AdjustTokenPrivileges(t, false, ref p, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
            }
            finally { CloseHandle(t); }
        }

        // ---- Explorer desta sessão (o de outro usuário conectado não é tocado)
        static List<Process> Explorers()
        {
            int sessao; using (var eu = Process.GetCurrentProcess()) sessao = eu.SessionId;
            var l = new List<Process>();
            foreach (var p in Process.GetProcessesByName("explorer")) if (p.SessionId == sessao) l.Add(p); else p.Dispose();
            return l;
        }
        public static void FecharExplorer() { foreach (var p in Explorers()) using (p) try { p.Kill(); p.WaitForExit(5000); } catch (InvalidOperationException) { } }

        // O Windows reabre o Explorer sozinho; se não reabrir em alguns segundos, abre daqui
        public static bool EsperarExplorer()
        {
            for (int n = 0; n < 60; n++)
            {
                var l = Explorers(); foreach (var p in l) p.Dispose();
                if (l.Count > 0) return true;
                if (n == 40) Process.Start(Path.Combine(Locais.Windows, "explorer.exe")).Dispose();
                System.Threading.Thread.Sleep(200);
            }
            return false;
        }

        // ---- roda um programa mostrando a saída enquanto ela sai. linha(texto, parcial): parcial = progresso que o programa vai reescrever.
        // Cancelar encerra o programa e lança OperationCanceledException.
        public static int AoVivo(string exe, string args, Action<string, bool> linha, Func<bool> parar, bool unicode = false)
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            // O sfc escreve em UTF-16; os outros, na página de código antiga
            psi.StandardOutputEncoding = psi.StandardErrorEncoding = unicode ? System.Text.Encoding.Unicode : System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            using (var p = new Process { StartInfo = psi })
            {
                p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) linha(e.Data, false); };
                p.Start();
                p.BeginErrorReadLine();
                var leitor = new System.Threading.Thread(() => { try { LerAoVivo(p.StandardOutput, linha); } catch (Exception ex) { App.Log(Path.GetFileName(exe) + ": " + ex.Message); } }) { IsBackground = true };
                leitor.Start();
                bool cancelou = false;
                while (!p.WaitForExit(150))
                    if (!cancelou && parar != null && parar()) { cancelou = true; try { p.Kill(); } catch { } }
                leitor.Join(3000);   // um processo filho pode segurar a saída aberta: não espera para sempre
                if (cancelou) throw new OperationCanceledException();
                return p.ExitCode;
            }
        }

        // \r sozinho = o programa volta ao começo da linha para reescrever o progresso
        public static void LerAoVivo(TextReader r, Action<string, bool> linha)
        {
            var sb = new System.Text.StringBuilder(); bool volta = false; int i;
            while ((i = r.Read()) >= 0)
            {
                char c = (char)i;
                if (c == '\n') { linha(sb.ToString().TrimEnd(), false); sb.Clear(); volta = false; }
                else if (c == '\r') { if (sb.Length > 0 && !volta && r.Peek() != '\n') linha(sb.ToString().TrimEnd(), true); volta = true; }
                else if (c == '\b') { if (sb.Length > 0) sb.Length--; }
                else if (c != '\0' && c != '\uFEFF') { if (volta) { sb.Clear(); volta = false; } sb.Append(c); if (r.Peek() < 0) linha(sb.ToString().TrimEnd(), true); }   // nada mais por enquanto: mostra o que já veio
            }
            if (sb.Length > 0) linha(sb.ToString().TrimEnd(), false);
        }

        // ---- roda um programa sem janela e entrega a saída linha a linha. limiteSeg = 0: espera até acabar.
        public static int Executar(string exe, string args, Action<string> linha, int limiteSeg, bool calado = false)
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            // Programas do Windows escrevem na página de código antiga; sem isto os acentos saem trocados
            psi.StandardOutputEncoding = psi.StandardErrorEncoding = System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            using (var p = new Process { StartInfo = psi })
            {
                p.OutputDataReceived += (s, e) => { if (e.Data != null && linha != null) linha(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (!calado && !string.IsNullOrEmpty(e.Data)) App.Log(Path.GetFileName(exe) + ": " + e.Data); };
                p.Start();
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (limiteSeg > 0 && !p.WaitForExit(limiteSeg * 1000)) { try { p.Kill(); } catch { } throw new Exception(Path.GetFileName(exe) + " demorou demais para responder."); }
                p.WaitForExit();   // sem limite, também espera o fim da leitura da saída
                return p.ExitCode;
            }
        }
    }
}
