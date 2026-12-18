using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace OmniAdmin
{
    // ---------------------------------------------------------------- linhas das tabelas

// ===== TRECHOS do Acoes.cs do OmniAdmin (referência, não compila sozinho) =====
// Remoto.* = consultas WMI locais ou em outro PC; no OmniTune use só o PC local.
    public class ProcessoRemoto { public string Nome { get; set; } public int Pid { get; set; } public string Usuario { get; set; } public double MemoriaMB { get; set; } public string MemoriaTxt { get; set; } public string Caminho { get; set; } }
    public class ServicoRemoto { public string Nome { get; set; } public string Exibicao { get; set; } public string Estado { get; set; } public string EstadoTxt { get; set; } public string Inicio { get; set; } }
    public class ProgramaRemoto { public string Pc { get; set; } public string Programa { get; set; } public string Versao { get; set; } public string Fabricante { get; set; } public string Instalado { get; set; } public string Desinstalar { get; set; } }

    public class DiscoInfo { public string Unidade { get; set; } public string Texto { get; set; } public double Uso { get; set; } public bool Critico { get; set; } }

    public class InfoPc
    {
        public string Pc = "", Host = "", Ip = "", SO = "", Modelo = "", Serie = "", Memoria = "", UltimoBoot = "", Ligado = "", UsuarioConsole = "", Erro = "", Mac = "", IpRede = "", Mascara = "";
        public bool Online;
        public List<DiscoInfo> Discos = new List<DiscoInfo>();
    }

    public class ConfigTarefa
    {
        public string Nome = "", Comando = "", Args = "", Tipo = "ONCE", Hora = "08:00", Data = "", Dia = "MON", Conta = "sistema", Usuario = "", Senha = "";
        public int Intervalo = 30;
        public bool Elevado;
    }

    // ---------------------------------------------------------------- tudo o que se faz em um PC

    public static partial class AcoesTrechos
    {
        // ===== Informações =====
        static string Ip(string pc)
        {
            try { return string.Join(", ", Dns.GetHostAddresses(pc).Where(x => x.AddressFamily == AddressFamily.InterNetwork).Select(x => x.ToString())); }
            catch { return "nome não resolvido"; }
        }

        public static InfoPc Info(string pc)
        {
            var info = new InfoPc { Pc = pc, Ip = Ip(pc) };
            info.Online = Remoto.Porta(pc, 445, 1500);
            ManagementScope s;
            try { s = Remoto.Wmi(pc); }
            catch (Exception ex) { info.Erro = ex.Message; return info; }
            try
            {
                var os = Remoto.Um(s, "SELECT Caption,BuildNumber,LastBootUpTime FROM Win32_OperatingSystem");
                if (os != null)
                {
                    info.SO = Remoto.Texto(os["Caption"]) + " (build " + Remoto.Texto(os["BuildNumber"]) + ")";
                    var b = Remoto.Texto(os["LastBootUpTime"]);
                    if (b != "")
                    {
                        var boot = ManagementDateTimeConverter.ToDateTime(b);
                        info.UltimoBoot = boot.ToString("dd/MM/yyyy HH:mm");
                        var d = DateTime.Now - boot;
                        info.Ligado = d.Days > 0 ? string.Format("{0} d {1} h {2} min", d.Days, d.Hours, d.Minutes) : string.Format("{0} h {1} min", d.Hours, d.Minutes);
                    }
                }
                try
                {
                    var c = Remoto.Um(s, "SELECT Name,Domain,Manufacturer,Model,TotalPhysicalMemory,UserName FROM Win32_ComputerSystem");
                    if (c != null)
                    {
                        info.Modelo = (Remoto.Texto(c["Manufacturer"]) + " " + Remoto.Texto(c["Model"])).Trim();
                        info.Memoria = (Convert.ToDouble(c["TotalPhysicalMemory"] ?? 0) / 1073741824.0).ToString("N1") + " GB";
                        info.Host = Remoto.Texto(c["Name"]);
                        info.UsuarioConsole = Remoto.Texto(c["UserName"]) != "" ? Remoto.Texto(c["UserName"]) : "ninguém";
                    }
                }
                catch { }
                try { var bi = Remoto.Um(s, "SELECT SerialNumber FROM Win32_BIOS"); if (bi != null) info.Serie = Remoto.Texto(bi["SerialNumber"]).Trim(); } catch { }
                try
                {
                    foreach (var x in Remoto.Consulta(s, "SELECT DeviceID,Size,FreeSpace FROM Win32_LogicalDisk WHERE DriveType=3"))
                    {
                        double tam = Convert.ToDouble(x["Size"] ?? 0), livre = Convert.ToDouble(x["FreeSpace"] ?? 0);
                        if (tam <= 0) continue;
                        info.Discos.Add(new DiscoInfo
                        {
                            Unidade = Remoto.Texto(x["DeviceID"]),
                            Texto = (livre / 1073741824.0).ToString("N1") + " GB livres de " + (tam / 1073741824.0).ToString("N1") + " GB",
                            Uso = 100 - livre / tam * 100, Critico = livre / tam < 0.10
                        });
                    }
                }
                catch { }
                try
                {
                    ManagementObject melhor = null; int pontos = -1;
                    foreach (var a in Remoto.Consulta(s, "SELECT Description,MACAddress,DefaultIPGateway,IPAddress,IPSubnet FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=True"))
                    {
                        if (Remoto.Texto(a["MACAddress"]) == "") continue;
                        int p = 0;
                        if (a["DefaultIPGateway"] != null) p += 2;
                        if (!Regex.IsMatch(Remoto.Texto(a["Description"]), @"(?i)wi-?fi|wireless|802\.11|virtual|vpn|hyper-v|vmware|virtualbox|bluetooth|loopback|tap-")) p += 4;
                        if (p > pontos) { pontos = p; melhor = a; }
                    }
                    if (melhor != null)
                    {
                        info.Mac = Remoto.Texto(melhor["MACAddress"]).Replace(':', '-').ToUpper();
                        var ips = melhor["IPAddress"] as string[] ?? new string[0];
                        var masc = melhor["IPSubnet"] as string[] ?? new string[0];
                        for (int k = 0; k < ips.Length; k++)
                            if (Regex.IsMatch(ips[k] ?? "", @"^\d+\.\d+\.\d+\.\d+$")) { info.IpRede = ips[k]; if (k < masc.Length) info.Mascara = masc[k]; break; }
                    }
                }
                catch { }
            }
            catch (Exception ex) { info.Erro = "Não foi possível ler os dados do PC: " + ex.Message; }
            if (info.Mac != "") Macs.Definir(pc, info.Mac, info.IpRede, info.Mascara);
            return info;
        }


        // ===== Liberar memória RAM em outro PC =====
        // Roda no PC (via WMI, como administrador) um PowerShell que tira da RAM o que os programas não estão usando
        // agora (EmptyWorkingSet em todos os processos) e esvazia a memória em espera (cache) do Windows.
        // Os programas continuam abertos: só recarregam o que precisarem.
        const string ScriptMemoria = @"$ErrorActionPreference='SilentlyContinue'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class OmniMem {
 [DllImport(""psapi.dll"")] public static extern bool EmptyWorkingSet(IntPtr h);
 [DllImport(""kernel32.dll"")] public static extern IntPtr OpenProcess(int a, bool b, int p);
 [DllImport(""kernel32.dll"")] public static extern bool CloseHandle(IntPtr h);
 [DllImport(""kernel32.dll"")] public static extern IntPtr GetCurrentProcess();
 [DllImport(""ntdll.dll"")] public static extern int NtSetSystemInformation(int c, ref int i, int t);
 [DllImport(""advapi32.dll"")] public static extern bool OpenProcessToken(IntPtr p, int a, out IntPtr t);
 [DllImport(""advapi32.dll"", CharSet=CharSet.Unicode)] public static extern bool LookupPrivilegeValue(string s, string n, out long l);
 [StructLayout(LayoutKind.Sequential, Pack=4)] public struct TP { public int C; public long L; public int A; }
 [DllImport(""advapi32.dll"")] public static extern bool AdjustTokenPrivileges(IntPtr t, bool d, ref TP n, int s, IntPtr a, IntPtr r);
 public static bool Priv(string nome) {
  IntPtr t; if (!OpenProcessToken(GetCurrentProcess(), 0x28, out t)) return false;
  long l; if (!LookupPrivilegeValue(null, nome, out l)) { CloseHandle(t); return false; }
  TP tp = new TP(); tp.C = 1; tp.L = l; tp.A = 2;
  bool ok = AdjustTokenPrivileges(t, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
  CloseHandle(t); return ok; }
 public static int Esvaziar() {
  int n = 0;
  foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcesses()) {
   try { if (p.Id > 4) { IntPtr h = OpenProcess(0x0500, false, p.Id); if (h != IntPtr.Zero) { if (EmptyWorkingSet(h)) n++; CloseHandle(h); } } } catch { }
  }
  return n; }
 public static bool Cache() { if (!Priv(""SeProfileSingleProcessPrivilege"")) return false; int c = 4; return NtSetSystemInformation(80, ref c, 4) == 0; }
}
'@
$os = Get-WmiObject Win32_OperatingSystem
$antes = [math]::Round($os.FreePhysicalMemory / 1024)
$total = [math]::Round($os.TotalVisibleMemorySize / 1024)
if (-not ('OmniMem' -as [type])) { 'ERRO|O PowerShell desse PC não deixou rodar o código (pode estar bloqueado por política).'; exit }
$n = [OmniMem]::Esvaziar()
$cache = [OmniMem]::Cache()
Start-Sleep -Milliseconds 800
$depois = [math]::Round((Get-WmiObject Win32_OperatingSystem).FreePhysicalMemory / 1024)
'RESULTADO|' + $antes + '|' + $depois + '|' + $total + '|' + $n + '|' + $cache";

        public static Res LiberarMemoria(string pc)
        {
            var b64 = Convert.ToBase64String(Encoding.Unicode.GetBytes(ScriptMemoria));
            var r = Remoto.CmdRemoto(pc, "powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + b64, 90);
            if (!r.Ok) return r;
            var linha = r.Saida.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).Select(x => x.Trim()).LastOrDefault(x => x.StartsWith("RESULTADO|") || x.StartsWith("ERRO|"));
            if (linha == null) return r.Terminou ? Res.Falha("O PC não devolveu o resultado." + (r.Saida != "" ? " " + r.Saida : "")) : Res.Sucesso("ainda rodando no PC (passou do tempo limite)");
            var p = linha.Split('|');
            if (p[0] == "ERRO") return Res.Falha(p.Length > 1 ? p[1] : "erro no PC");
            double antes, depois, total; int n;
            if (p.Length < 6 || !double.TryParse(p[1], out antes) || !double.TryParse(p[2], out depois) || !double.TryParse(p[3], out total) || !int.TryParse(p[4], out n)) return Res.Sucesso(linha);
            bool cache = p[5].Trim().Equals("True", StringComparison.OrdinalIgnoreCase);
            Func<double, string> gb = mb => mb >= 1024 ? (mb / 1024).ToString("0.0") + " GB" : mb.ToString("0") + " MB";
            double lib = Math.Max(0, depois - antes);
            int uso = total > 0 ? (int)Math.Round(100 * (1 - depois / total)) : 0;
            var res = Res.Sucesso("liberou " + gb(lib) + " · agora " + gb(depois) + " livres de " + gb(total) + " (" + uso + "% em uso)" + (cache ? "" : " · sem limpar o cache do Windows"));
            res.Dados = new double[] { antes, depois, total };
            return res;
        }


        // ===== Processos =====
        public static List<ProcessoRemoto> Processos(string pc)
        {
            var us = Remoto.UsuariosSessao(pc);
            var s = Remoto.Wmi(pc);
            var l = new List<ProcessoRemoto>();
            foreach (var p in Remoto.Consulta(s, "SELECT Name,ProcessId,SessionId,WorkingSetSize,ExecutablePath FROM Win32_Process"))
            {
                int sid = Convert.ToInt32(p["SessionId"] ?? 0);
                double mb = Convert.ToDouble(p["WorkingSetSize"] ?? 0) / 1048576.0;
                string u; if (sid == 0) u = "sistema"; else if (!us.TryGetValue(sid, out u)) u = "sessão " + sid;
                l.Add(new ProcessoRemoto { Nome = Remoto.Texto(p["Name"]), Pid = Convert.ToInt32(p["ProcessId"]), Usuario = u, MemoriaMB = mb, MemoriaTxt = mb.ToString("N0") + " MB", Caminho = Remoto.Texto(p["ExecutablePath"]) });
            }
            return l.OrderByDescending(x => x.MemoriaMB).ToList();
        }

        public static Res Finalizar(string pc, int pid)
        {
            var s = Remoto.Wmi(pc);
            var p = Remoto.Um(s, "SELECT * FROM Win32_Process WHERE ProcessId=" + pid);
            if (p == null) return Res.Falha("O processo não existe mais (já foi encerrado).");
            uint r = Remoto.Metodo(p, "Terminate");
            return r == 0 ? Res.Sucesso() : Res.Falha("O Windows recusou finalizar o processo (código " + r + "). Verifique suas permissões.");
        }

        // ===== Serviços =====
        public static string EstadoPt(string e)
        {
            switch (e) { case "Running": return "Em execução"; case "Stopped": return "Parado"; case "Start Pending": return "Iniciando"; case "Stop Pending": return "Parando"; case "Paused": return "Pausado"; }
            return e;
        }
        public static List<ServicoRemoto> Servicos(string pc)
        {
            var s = Remoto.Wmi(pc);
            return Remoto.Consulta(s, "SELECT Name,DisplayName,State,StartMode FROM Win32_Service").Select(x =>
            {
                var m = Remoto.Texto(x["StartMode"]);
                return new ServicoRemoto
                {
                    Nome = Remoto.Texto(x["Name"]), Exibicao = Remoto.Texto(x["DisplayName"]), Estado = Remoto.Texto(x["State"]), EstadoTxt = EstadoPt(Remoto.Texto(x["State"])),
                    Inicio = m == "Auto" ? "Automático" : m == "Disabled" ? "Desativado" : m
                };
            }).OrderBy(x => x.Exibicao).ToList();
        }

        public static Res Servico(string pc, string nome, string op)
        {
            var s = Remoto.Wmi(pc);
            var info = Remoto.EstadoServico(s, nome, op);
            var x = Remoto.Um(s, "SELECT State FROM Win32_Service WHERE Name='" + Remoto.Escapar(nome) + "'");
            return new Res { Ok = true, Saida = x == null ? "" : EstadoPt(Remoto.Texto(x["State"])), Erro = string.Join("; ", info.Obs) };
        }


        // ===== Programas =====
        const uint HKLM = 2147483650;
        static string RegStr(ManagementClass reg, string chave, string valor)
        {
            try
            {
                var e = reg.GetMethodParameters("GetStringValue");
                e["hDefKey"] = HKLM; e["sSubKeyName"] = chave; e["sValueName"] = valor;
                var r = reg.InvokeMethod("GetStringValue", e, null);
                return r == null ? null : r["sValue"] as string;
            }
            catch { return null; }
        }

        public static List<ProgramaRemoto> Programas(string pc, string filtro)
        {
            var s = Remoto.Wmi(pc, @"root\default");
            var l = new List<ProgramaRemoto>();
            var vistos = new HashSet<string>();
            filtro = (filtro ?? "").Trim();
            using (var reg = new ManagementClass(s, new ManagementPath("StdRegProv"), null))
            {
                foreach (var b in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                {
                    string[] nomes = null;
                    try
                    {
                        var e = reg.GetMethodParameters("EnumKey"); e["hDefKey"] = HKLM; e["sSubKeyName"] = b;
                        var r = reg.InvokeMethod("EnumKey", e, null);
                        nomes = r == null ? null : r["sNames"] as string[];
                    }
                    catch { }
                    if (nomes == null) continue;
                    foreach (var k in nomes)
                    {
                        var ch = b + "\\" + k;
                        var nome = RegStr(reg, ch, "DisplayName");
                        if (string.IsNullOrEmpty(nome)) continue;
                        if (filtro != "" && nome.IndexOf(filtro, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var ver = RegStr(reg, ch, "DisplayVersion") ?? "";
                        if (!vistos.Add(nome + "|" + ver)) continue;
                        var data = RegStr(reg, ch, "InstallDate") ?? "";
                        var m = Regex.Match(data, @"^(\d{4})(\d{2})(\d{2})$");
                        if (m.Success) data = m.Groups[3].Value + "/" + m.Groups[2].Value + "/" + m.Groups[1].Value;
                        var des = RegStr(reg, ch, "QuietUninstallString");
                        if (string.IsNullOrEmpty(des)) des = RegStr(reg, ch, "UninstallString");
                        l.Add(new ProgramaRemoto { Pc = pc, Programa = nome, Versao = ver, Fabricante = RegStr(reg, ch, "Publisher") ?? "", Instalado = data, Desinstalar = des ?? "" });
                    }
                }
            }
            return l.OrderBy(x => x.Programa).ToList();
        }

        public static Res Desinstalar(string pc, string comando)
        {
            if (string.IsNullOrEmpty(comando)) return Res.Falha("Este programa não tem comando de desinstalação no registro.");
            if (Regex.IsMatch(comando, "(?i)msiexec"))
            {
                comando = Regex.Replace(Regex.Replace(comando, @"(?i)/I\{", "/X{"), "(?i)/I ", "/X ");
                if (!Regex.IsMatch(comando, "(?i)/qn|/quiet|/passive")) comando += " /qn /norestart";
            }
            return Remoto.CmdRemoto(pc, comando, 300);
        }

    }

    public class ArquivoLimpo { public string Pc { get; set; } public string Arquivo { get; set; } public long Bytes { get; set; } public string Tamanho { get; set; } public string Situacao { get; set; } public string Tom { get; set; } }
    public class TotalLimpeza { public string Pc { get; set; } public string Local { get; set; } public int Arquivos { get; set; } public long Bytes { get; set; } public string Tamanho { get; set; } public int EmUso { get; set; } public string Situacao { get; set; } public string Tom { get; set; } }

    public class Limpeza
    {
        public volatile bool Cancelar;
        public string Pc = "", Local = "", Raiz = "";
        public long Arquivos, Bytes;
        public readonly System.Collections.Concurrent.ConcurrentQueue<ArquivoLimpo> Fila = new System.Collections.Concurrent.ConcurrentQueue<ArquivoLimpo>();
        public StreamWriter Escritor;

        static string Tam(long b) { return Ui.Tamanho(b); }

        void Registrar(string caminho, long tam, bool ok)
        {
            var rel = caminho;
            if (Raiz != "" && rel.StartsWith(Raiz, StringComparison.OrdinalIgnoreCase)) rel = @"C:\" + rel.Substring(Raiz.Length).TrimStart('\\');
            Fila.Enqueue(new ArquivoLimpo { Pc = Pc, Arquivo = rel, Bytes = tam, Tamanho = Tam(tam), Situacao = ok ? "Apagado" : "Em uso (mantido)", Tom = ok ? "ok" : "aviso" });
            if (Escritor != null) try { Escritor.WriteLine(Pc + "\t" + (ok ? "apagado" : "em uso (mantido)") + "\t" + Tam(tam) + "\t" + rel); } catch { }
        }

        // Apaga o conteúdo de uma pasta (a pasta fica). Arquivos em uso são pulados. Junções são removidas sem entrar nelas.
        int[] ApagarConteudo(string pasta, ref long bytes, out bool existe)
        {
            int arqs = 0, emUso = 0; existe = false;
            if (!Directory.Exists(pasta)) return new[] { 0, 0 };
            existe = true;
            var pilha = new Stack<string>(); var pastas = new List<string>();
            pilha.Push(pasta);
            while (pilha.Count > 0 && !Cancelar)
            {
                var info = new DirectoryInfo(pilha.Pop());
                FileInfo[] fs;
                try { fs = info.GetFiles(); } catch { emUso++; continue; }
                foreach (var f in fs)
                {
                    if (Cancelar) break;
                    long t = 0; try { t = f.Length; } catch { }
                    try
                    {
                        if (f.IsReadOnly) f.IsReadOnly = false;
                        f.Delete();
                        arqs++; bytes += t;
                        Interlocked.Increment(ref Arquivos); Interlocked.Add(ref Bytes, t);
                        Registrar(f.FullName, t, true);
                    }
                    catch { emUso++; Registrar(f.FullName, t, false); }
                }
                DirectoryInfo[] ds;
                try { ds = info.GetDirectories(); } catch { continue; }
                foreach (var d in ds)
                {
                    if ((d.Attributes & FileAttributes.ReparsePoint) != 0) { try { d.Delete(); } catch { } continue; }
                    pastas.Add(d.FullName); pilha.Push(d.FullName);
                }
            }
            for (int i = pastas.Count - 1; i >= 0; i--) try { Directory.Delete(pastas[i], false); } catch { }
            return new[] { arqs, emUso };
        }

        static IEnumerable<DirectoryInfo> Subpastas(string p)
        {
            try { return new DirectoryInfo(p).GetDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0).ToArray(); }
            catch { return new DirectoryInfo[0]; }
        }

        // locais: win, users, smart, prefetch, navegador, fecharnav
        public List<TotalLimpeza> LimparPc(string pc, ICollection<string> locais)
        {
            Pc = pc; Local = "conectando...";
            bool local = pc == "" || pc == "." || pc.Equals("localhost", StringComparison.OrdinalIgnoreCase) || pc.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
            string raiz;
            if (local) raiz = @"C:\";
            else
            {
                if (!Remoto.Porta(pc, 445, 2000)) throw new Exception("PC offline ou inacessível (porta 445).");
                raiz = @"\\" + pc + @"\C$";
            }
            Raiz = raiz;
            Func<string[], string> J = partes => Path.Combine(new[] { raiz }.Concat(partes).ToArray());
            if (!Directory.Exists(J(new[] { "Windows" }))) throw new Exception("Sem acesso ao C$ do PC (é preciso ser administrador no PC).");
            if (locais.Contains("fecharnav"))
            {
                foreach (var proc in new[] { "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe" })
                    Remoto.Executar("taskkill.exe", (local ? "" : "/s \"" + pc + "\" ") + "/im " + proc + " /f /t", 15);
                Thread.Sleep(800);
            }
            var alvos = new List<KeyValuePair<string, List<string>>>();
            if (locais.Contains("win")) alvos.Add(new KeyValuePair<string, List<string>>("Temp do Windows", new List<string> { J(new[] { "Windows", "Temp" }) }));
            if (locais.Contains("users")) alvos.Add(new KeyValuePair<string, List<string>>("Temp dos usuários", Subpastas(J(new[] { "Users" })).Select(u => Path.Combine(u.FullName, "AppData", "Local", "Temp")).ToList()));
            if (locais.Contains("prefetch")) alvos.Add(new KeyValuePair<string, List<string>>("Prefetch do Windows", new List<string> { J(new[] { "Windows", "Prefetch" }) }));
            if (locais.Contains("navegador"))
            {
                var cache = new List<string>();
                foreach (var u in Subpastas(J(new[] { "Users" })))
                {
                    var la = Path.Combine(u.FullName, "AppData", "Local"); var ra = Path.Combine(u.FullName, "AppData", "Roaming");
                    foreach (var ud in new[] { Path.Combine(la, "Google", "Chrome", "User Data"), Path.Combine(la, "Microsoft", "Edge", "User Data"), Path.Combine(la, "BraveSoftware", "Brave-Browser", "User Data") })
                        foreach (var pf in Subpastas(ud))
                            foreach (var c in new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage" }) cache.Add(Path.Combine(pf.FullName, c));
                    foreach (var ff in new[] { Path.Combine(la, "Mozilla", "Firefox", "Profiles"), Path.Combine(ra, "Mozilla", "Firefox", "Profiles") })
                        foreach (var pf in Subpastas(ff)) cache.Add(Path.Combine(pf.FullName, "cache2"));
                }
                alvos.Add(new KeyValuePair<string, List<string>>("Cache de navegador", cache));
            }
            var linhas = new List<TotalLimpeza>();
            foreach (var a in alvos)
            {
                if (Cancelar) break;
                Local = a.Key;
                int arqs = 0, uso = 0, perfis = 0; long bytes = 0; bool algum = false;
                foreach (var p in a.Value)
                {
                    if (Cancelar) break;
                    bool ex;
                    var r = ApagarConteudo(p, ref bytes, out ex);
                    if (ex) { algum = true; perfis++; }
                    arqs += r[0]; uso += r[1];
                }
                var nome = a.Key == "Temp dos usuários" ? "Temp dos usuários (" + perfis + " perfis)" : a.Key;
                linhas.Add(new TotalLimpeza { Pc = pc, Local = nome, Arquivos = arqs, Bytes = bytes, Tamanho = Tam(bytes), EmUso = uso, Situacao = algum ? (uso > 0 ? uso + " em uso" : "Limpo") : "Pasta não existe", Tom = algum ? (uso > 0 ? "aviso" : "ok") : "neutro" });
            }
            return linhas;
        }
    }
}

