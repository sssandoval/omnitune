<# : Diagnostico do PC - OmniTune. Somente leitura: nao muda nada no Windows.
@echo off
chcp 65001 >nul
title Diagnostico do PC
set "OT_ARQUIVO=%~f0"
if /i "%~1"=="--direto" goto rodar
net session >nul 2>&1
if not errorlevel 1 goto rodar
echo Pedindo permissao de administrador para ler tambem a saude dos discos.
echo Se voce recusar, o diagnostico continua com um pouco menos de dados.
powershell -NoProfile -Command "try { Start-Process -Verb RunAs -FilePath $env:OT_ARQUIVO -ArgumentList '--direto' -ErrorAction Stop } catch { exit 1 }"
if not errorlevel 1 exit /b
:rodar
powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-Expression (Get-Content -LiteralPath $env:OT_ARQUIVO -Raw -Encoding UTF8)"
set "OT_CODIGO=%errorlevel%"
if not defined OT_SEM_PAUSA pause
exit /b %OT_CODIGO%
#>

# ===================================================================== DIAGNÓSTICO DO PC
# Arquivo gerado por coletor\Gerar.ps1 a partir de src\Diagnostico.cs. Não edite aqui.
# Lê o estado do PC e salva um .json ao lado deste arquivo. Não apaga, não muda e não envia nada pela internet
# (só faz 4 pings para 1.1.1.1 para medir a resposta da rede).
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
$ErrorActionPreference = 'Stop'
try {
    Write-Host ''
    Write-Host '  Lendo o estado do PC. Costuma levar menos de um minuto...'
    Add-Type -ReferencedAssemblies System.Core, System.Management, System.Web.Extensions, Microsoft.CSharp -TypeDefinition @'
// ATENÇÃO: este arquivo também vai inteiro dentro do coletor\Diagnostico.cmd (ver coletor\Gerar.ps1).
// Por isso não pode usar nada do resto do OmniTune, nem WPF. É SOMENTE LEITURA: nada aqui muda o Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace OmniTune.Diagnostico
{
    // Os nomes em minúsculas são os do JSON
    public class Item
    {
        public string nome = "", valor = "", estado = "info", fazer = "";   // estado: ok | atencao | problema | info
        public int pontos;          // quanto tira da nota
        public double uso = -1;     // 0 a 100 desenha uma barra; -1 = sem barra
    }
    public class Tabela { public string titulo = ""; public string[] colunas = new string[0]; public List<string[]> linhas = new List<string[]>(); public List<double> barras = new List<double>(); }
    public class Area
    {
        public string id = "", nome = ""; public List<Item> itens = new List<Item>(); public List<Tabela> tabelas = new List<Tabela>();
        public Item Info(string n, string v) { return Por(n, v, "info", "", 0); }
        public Item Ok(string n, string v) { return Por(n, v, "ok", "", 0); }
        public Item Atencao(string n, string v, string f, int p) { return Por(n, v, "atencao", f, p); }
        public Item Problema(string n, string v, string f, int p) { return Por(n, v, "problema", f, p); }
        Item Por(string n, string v, string e, string f, int p) { var i = new Item { nome = n, valor = v, estado = e, fazer = f, pontos = p }; itens.Add(i); return i; }
        public Tabela Tab(string t, params string[] c) { var x = new Tabela { titulo = t, colunas = c }; tabelas.Add(x); return x; }
    }
    public class Relatorio
    {
        public string formato = "omnitune-diagnostico"; public int versao = 1;
        public string gerado = "", origem = "", pc = "", usuario = ""; public bool administrador;
        public int nota; public string frase = ""; public List<Area> areas = new List<Area>();
    }

    public static class Coletor
    {
        static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
        static readonly string DiscoWindows = Path.GetPathRoot(Environment.SystemDirectory);

        class Parte { public string Id, Nome; public Action<Area> Ler; }
        static readonly Parte[] partes =
        {
            new Parte { Id = "sistema", Nome = "Sistema", Ler = LerSistema },
            new Parte { Id = "discos", Nome = "Espaço em disco", Ler = LerDiscos },
            new Parte { Id = "saude-discos", Nome = "Saúde dos discos", Ler = LerSaudeDiscos },
            new Parte { Id = "processos", Nome = "Programas abertos", Ler = LerProcessos },
            new Parte { Id = "inicializacao", Nome = "Inicialização", Ler = LerInicializacao },
            new Parte { Id = "eventos", Nome = "Erros recentes", Ler = LerEventos },
            new Parte { Id = "drivers", Nome = "Drivers", Ler = LerDrivers },
            new Parte { Id = "seguranca", Nome = "Segurança", Ler = LerSeguranca },
            new Parte { Id = "atualizacoes", Nome = "Atualizações", Ler = LerAtualizacoes },
            new Parte { Id = "rede", Nome = "Rede", Ler = LerRede },
            new Parte { Id = "servicos", Nome = "Serviços", Ler = LerServicos },
            new Parte { Id = "bateria", Nome = "Bateria", Ler = LerBateria },
            new Parte { Id = "programas", Nome = "Programas instalados", Ler = LerProgramas }
        };
        public static string[] Ids { get { return partes.Select(p => p.Id).ToArray(); } }

        // ---------------------------------------------------------------- montar
        public static Relatorio Gerar(string origem)
        {
            var r = new Relatorio { origem = origem, gerado = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), pc = Environment.MachineName, usuario = Environment.UserName, administrador = Administrador };
            var fios = new List<Thread>(); var prontas = new Area[partes.Length];
            for (int n = 0; n < partes.Length; n++)
            {
                int i = n;
                var t = new Thread(() => { var a = Ler(partes[i]); lock (prontas) prontas[i] = a; }) { IsBackground = true };
                t.Start(); fios.Add(t);
            }
            // Uma parte travada (disco com defeito, WMI quebrado) não pode segurar o relatório inteiro
            var fim = DateTime.UtcNow.AddSeconds(40);
            foreach (var t in fios) t.Join(Math.Max(1, (int)(fim - DateTime.UtcNow).TotalMilliseconds));
            lock (prontas)
                for (int i = 0; i < partes.Length; i++)
                    r.areas.Add(prontas[i] ?? Vazia(partes[i], "O Windows demorou demais para responder."));
            // Nenhuma área sozinha derruba mais que 30 pontos
            r.nota = Math.Max(0, 100 - r.areas.Sum(a => Math.Min(30, a.itens.Sum(i => i.pontos))));
            bool ruim = r.areas.Any(a => a.itens.Any(i => i.estado == "problema"));
            r.frase = r.nota >= 85 && !ruim ? "O PC está bem" : r.nota >= 60 ? "O PC precisa de atenção" : "O PC precisa de cuidados";
            return r;
        }

        public static Area Uma(string id) { var p = partes.FirstOrDefault(x => x.Id == id); return p == null ? null : Ler(p); }

        static Area Ler(Parte p)
        {
            var a = new Area { id = p.Id, nome = p.Nome };
            try { p.Ler(a); return a; } catch (Exception ex) { return Vazia(p, ex.Message); }
        }
        static Area Vazia(Parte p, string motivo) { var a = new Area { id = p.Id, nome = p.Nome }; a.Info("Não foi possível ler", motivo); return a; }

        public static string Json(object o) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 50 }.Serialize(o); }

        // ---------------------------------------------------------------- ajudas
        static bool Administrador { get { using (var i = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(i).IsInRole(WindowsBuiltInRole.Administrator); } }

        static List<Dictionary<string, object>> Wmi(string escopo, string consulta)
        {
            var l = new List<Dictionary<string, object>>();
            using (var b = new ManagementObjectSearcher(escopo, consulta))
            using (var r = b.Get())
                foreach (ManagementObject o in r) using (o) l.Add(o.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => p.Value));
            return l;
        }
        // Para o que pode faltar (sem administrador, Windows Server, notebook...): vazio em vez de erro
        static List<Dictionary<string, object>> Tentar(string escopo, string consulta) { try { return Wmi(escopo, consulta); } catch { return new List<Dictionary<string, object>>(); } }
        const string Cim = @"root\cimv2", Arm = @"root\Microsoft\Windows\Storage", Bruto = @"root\wmi";

        static string T(Dictionary<string, object> d, string c) { object o; return d.TryGetValue(c, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture).Trim() : ""; }
        static double N(Dictionary<string, object> d, string c) { double v; return double.TryParse(T(d, c), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static DateTime? Data(string wmi) { try { return ManagementDateTimeConverter.ToDateTime(wmi); } catch { return null; } }

        static string Tam(double b)
        {
            string[] u = { "bytes", "KB", "MB", "GB", "TB" }; int i = 0;
            while (b >= 1024 && i < u.Length - 1) { b /= 1024; i++; }
            return b.ToString(i < 2 ? "0" : "0.#", Br) + " " + u[i];
        }
        static string Dia(DateTime d) { return d.ToString("dd/MM/yyyy", Br); }
        static string Plural(int n, string um, string varios) { return n + " " + (n == 1 ? um : varios); }

        static object Reg(RegistryHive h, string chave, string nome)
        {
            try { using (var b = RegistryKey.OpenBaseKey(h, RegistryView.Registry64)) using (var k = b.OpenSubKey(chave)) return k == null ? null : k.GetValue(nome); } catch { return null; }
        }
        static bool ExisteChave(string chave) { try { using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (var k = b.OpenSubKey(chave)) return k != null; } catch { return false; } }

        // ---------------------------------------------------------------- ao vivo
        [StructLayout(LayoutKind.Sequential)] struct MEMORIA { public uint Tam, Carga; public ulong Total, Livre, A, B, C, D, E; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORIA m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long ocioso, out long nucleo, out long usuario);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        static MEMORIA Memoria() { var m = new MEMORIA(); m.Tam = (uint)Marshal.SizeOf(typeof(MEMORIA)); GlobalMemoryStatusEx(ref m); return m; }

        static readonly object travaVivo = new object();
        static long cpuOcioso, cpuTotal; static double discoOcioso, discoTempo; static Dictionary<string, object> ultimo; static int quando;
        public static Dictionary<string, object> AoVivo()
        {
            lock (travaVivo)
            {
                // Duas abas abertas não podem estragar a conta uma da outra
                if (ultimo != null && unchecked(Environment.TickCount - quando) < 600) return ultimo;
                long o, n, u; GetSystemTimes(out o, out n, out u);
                double cpu = cpuTotal == 0 || n + u == cpuTotal ? 0 : 100.0 * (1 - (double)(o - cpuOcioso) / (n + u - cpuTotal));   // o núcleo já inclui o ocioso
                cpuOcioso = o; cpuTotal = n + u;
                double disco = -1;
                foreach (var d in Tentar(Cim, "SELECT PercentIdleTime,Timestamp_Sys100NS FROM Win32_PerfRawData_PerfDisk_PhysicalDisk WHERE Name='_Total'"))
                {
                    double i = N(d, "PercentIdleTime"), t = N(d, "Timestamp_Sys100NS");
                    if (discoTempo > 0 && t > discoTempo) disco = Entre(100 - 100 * (i - discoOcioso) / (t - discoTempo));
                    discoOcioso = i; discoTempo = t;
                }
                var m = Memoria();
                ultimo = new Dictionary<string, object> { { "cpu", Math.Round(Entre(cpu), 1) }, { "ram", Math.Round(100.0 * (m.Total - m.Livre) / Math.Max(1, m.Total), 1) }, { "ramTexto", Tam(m.Total - m.Livre) + " de " + Tam(m.Total) }, { "disco", Math.Round(disco, 1) } };
                quando = Environment.TickCount;
                return ultimo;
            }
        }
        static double Entre(double v) { return Math.Max(0, Math.Min(100, v)); }

        // ---------------------------------------------------------------- sistema e peças
        static void LerSistema(Area a)
        {
            const string nt = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            int build; int.TryParse(Convert.ToString(Reg(RegistryHive.LocalMachine, nt, "CurrentBuildNumber")), out build);
            var nome = Convert.ToString(Reg(RegistryHive.LocalMachine, nt, "ProductName")); if (build >= 22000) nome = nome.Replace("Windows 10", "Windows 11");
            var versao = nome + " " + Reg(RegistryHive.LocalMachine, nt, "DisplayVersion") + " (build " + build + "." + Reg(RegistryHive.LocalMachine, nt, "UBR") + ")";
            // Fim do suporte nas edições Home e Pro
            var fins = new Dictionary<int, DateTime> { { 19045, new DateTime(2025, 10, 14) }, { 22000, new DateTime(2023, 10, 10) }, { 22621, new DateTime(2024, 10, 8) }, { 22631, new DateTime(2025, 11, 11) }, { 26100, new DateTime(2026, 10, 13) }, { 26200, new DateTime(2027, 10, 12) } };
            var edicao = Convert.ToString(Reg(RegistryHive.LocalMachine, nt, "EditionID")); DateTime fim = DateTime.MaxValue;
            bool comum = edicao.StartsWith("Core") || edicao.StartsWith("Professional");
            if (comum && !fins.TryGetValue(build, out fim)) fim = build > 0 && build < 19045 ? new DateTime(2024, 6, 11) : DateTime.MaxValue;
            if (comum && fim < DateTime.Today) a.Atencao("Windows", versao, "O suporte gratuito desta versão terminou em " + Dia(fim) + ". Atualize para uma versão mais nova do Windows 11 ou, no Windows 10, confira se o PC está no programa de atualizações estendidas (ESU).", 5);
            else a.Ok("Windows", versao);

            var lic = Tentar(Cim, "SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL");
            if (lic.Count == 0) a.Info("Ativação", "Não foi possível ler");
            else if (lic.Any(x => T(x, "LicenseStatus") == "1")) a.Ok("Ativação", "Ativado");
            else a.Atencao("Ativação", "Não ativado", "Confira em Configurações, Ativação.", 5);

            var lig = TimeSpan.FromMilliseconds(GetTickCount64()); var txt = lig.Days > 0 ? Plural(lig.Days, "dia", "dias") + " e " + lig.Hours + " h" : lig.Hours + " h " + lig.Minutes + " min";
            if (lig.TotalDays >= 7) a.Atencao("Ligado há", txt, "Reinicie o PC para renovar a memória e terminar atualizações.", 5); else a.Ok("Ligado há", txt);
            var q = Eventos("System", "Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41", 30, 1);
            a.Info("Último desligamento inesperado", q.Count == 0 ? "Nenhum nos últimos 30 dias" : q[0].Quando.ToString("dd/MM/yyyy HH:mm", Br));

            foreach (var c in Tentar(Cim, "SELECT Name,NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor")) a.Info("Processador", T(c, "Name") + ", " + T(c, "NumberOfCores") + " núcleos, " + T(c, "NumberOfLogicalProcessors") + " threads");
            var m = Memoria(); double usada = 100.0 * (m.Total - m.Livre) / Math.Max(1, m.Total); var tu = Tam(m.Total - m.Livre) + " em uso de " + Tam(m.Total);
            (usada >= 85 ? a.Atencao("Memória", tu, "Feche programas que não está usando. Se for sempre assim, considere mais memória.", 10) : a.Ok("Memória", tu)).uso = Math.Round(usada, 1);
            var pentes = Tentar(Cim, "SELECT DeviceLocator,Capacity,ConfiguredClockSpeed,SMBIOSMemoryType,Manufacturer FROM Win32_PhysicalMemory");
            if (pentes.Count > 0)
            {
                var t = a.Tab("Pentes de memória", "Encaixe", "Tamanho", "Tipo", "Velocidade", "Fabricante");
                foreach (var p in pentes) { string k = T(p, "SMBIOSMemoryType"); t.linhas.Add(new[] { T(p, "DeviceLocator"), Tam(N(p, "Capacity")), k == "24" ? "DDR3" : k == "26" ? "DDR4" : k == "34" ? "DDR5" : "Outro", T(p, "ConfiguredClockSpeed") + " MHz", T(p, "Manufacturer") }); }
            }
            foreach (var v in Tentar(Cim, "SELECT Name,DriverVersion,DriverDate,PNPDeviceID FROM Win32_VideoController").Where(x => T(x, "PNPDeviceID").StartsWith("PCI", StringComparison.OrdinalIgnoreCase)))
            {
                var d = Data(T(v, "DriverDate")); var s = T(v, "Name") + ", driver " + T(v, "DriverVersion") + (d == null ? "" : " de " + Dia(d.Value));
                if (d != null && d.Value < DateTime.Today.AddYears(-2)) a.Atencao("Placa de vídeo", s, "O driver tem mais de 2 anos. Procure uma versão nova no site do fabricante da placa.", 3); else a.Ok("Placa de vídeo", s);
            }
            foreach (var b in Tentar(Cim, "SELECT Manufacturer,Product FROM Win32_BaseBoard")) a.Info("Placa-mãe", T(b, "Manufacturer") + " " + T(b, "Product"));
            foreach (var b in Tentar(Cim, "SELECT SMBIOSBIOSVersion,ReleaseDate FROM Win32_BIOS")) { var d = Data(T(b, "ReleaseDate")); a.Info("BIOS", T(b, "SMBIOSBIOSVersion") + (d == null ? "" : " de " + Dia(d.Value))); }
            // Muitas placas devolvem um valor fixo sem sentido: só vale o que parece de verdade
            var graus = Tentar(Bruto, "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature").Select(x => N(x, "CurrentTemperature") / 10 - 273.15).Where(x => x > 30 && x < 115).ToList();
            a.Info("Temperatura", graus.Count == 0 ? "Não disponível neste PC" : graus.Max().ToString("0", Br) + " °C, medida pela placa-mãe");
        }

        // ---------------------------------------------------------------- discos
        static void LerDiscos(Area a)
        {
            foreach (var d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    bool win = string.Equals(d.Name, DiscoWindows, StringComparison.OrdinalIgnoreCase);
                    double livre = 100.0 * d.AvailableFreeSpace / Math.Max(1, d.TotalSize);
                    string n = d.Name.TrimEnd('\\') + (win ? " (Windows)" : d.VolumeLabel == "" ? "" : " " + d.VolumeLabel), v = Tam(d.AvailableFreeSpace) + " livres de " + Tam(d.TotalSize);
                    Item i;
                    if (win && livre < 8) i = a.Problema(n, v, "O Windows fica lento e pode não atualizar com o disco cheio. Use a Limpeza do OmniTune e mova arquivos grandes para outro disco.", 20);
                    else if (win && livre < 15) i = a.Atencao(n, v, "Libere espaço antes que o Windows fique lento. Comece pela Limpeza do OmniTune.", 15);
                    else if (!win && livre < 5) i = a.Atencao(n, v, "O disco está quase cheio. Veja o que pode sair dele.", 5);
                    else i = a.Ok(n, v);
                    i.uso = Math.Round(100 - livre, 1);
                }
                catch (IOException) { }   // disco que sumiu no meio da leitura
        }

        static void LerSaudeDiscos(Area a)
        {
            var boot = Tentar(Arm, "SELECT Number FROM MSFT_Disk WHERE IsBoot=TRUE").Select(x => T(x, "Number")).ToList();
            bool leuDesgaste = false;
            using (var b = new ManagementObjectSearcher(Arm, "SELECT * FROM MSFT_PhysicalDisk"))
            using (var r = b.Get())
                foreach (ManagementObject o in r)
                    using (o)
                    {
                        var d = o.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => p.Value);
                        string tipo = T(d, "MediaType") == "4" ? "SSD" : T(d, "MediaType") == "3" ? "HD" : T(d, "BusType") == "7" ? "USB" : "Tipo desconhecido", saude = T(d, "HealthStatus"), extra = "";
                        double desgaste = -1;
                        try
                        {
                            foreach (ManagementObject c in o.GetRelated("MSFT_StorageReliabilityCounter"))
                                using (c)
                                {
                                    var k = c.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => p.Value); leuDesgaste = true;
                                    if (N(k, "Temperature") > 0) extra += ", " + T(k, "Temperature") + " °C";
                                    if (N(k, "PowerOnHours") > 0) extra += ", " + N(k, "PowerOnHours").ToString("N0", Br) + " horas de uso";
                                    if (tipo == "SSD" && T(k, "Wear") != "") { desgaste = N(k, "Wear"); extra += ", " + desgaste.ToString("0", Br) + "% da vida útil gasta"; }
                                }
                        }
                        catch (ManagementException) { }   // precisa de administrador
                        bool win = boot.Contains(T(d, "DeviceId")); string n = T(d, "FriendlyName") + (win ? " (Windows)" : ""), v = tipo + " de " + Tam(N(d, "Size")) + extra;
                        if (saude == "2") a.Problema(n, v + ": com defeito", "Copie seus arquivos agora e troque o disco.", 30);
                        else if (saude == "1") a.Problema(n, v + ": com sinais de defeito", "Copie seus arquivos o quanto antes e planeje trocar o disco.", 30);
                        else if (desgaste >= 90) a.Atencao(n, v, "O SSD está perto do fim da vida útil. Mantenha cópias e planeje a troca.", 10);
                        else if (win && tipo == "HD") a.Atencao(n, v, "O Windows está em um HD. Passar para um SSD é o que mais deixa o PC rápido.", 5);
                        else if (saude == "0") a.Ok(n, v); else a.Info(n, v + ": saúde não informada");
                    }
            if (a.itens.Count == 0) a.Info("Discos", "O Windows não informou a saúde dos discos");
            var smart = Tentar(Bruto, "SELECT PredictFailure FROM MSStorageDriver_FailurePredictStatus");
            if (smart.Any(x => T(x, "PredictFailure") == "True")) a.Problema("Previsão de falha", "Um disco avisou que vai falhar", "Copie seus arquivos agora e troque o disco.", 30);
            else if (smart.Count > 0) a.Ok("Previsão de falha", "Nenhum aviso dos discos");
            if (!Administrador && !leuDesgaste) a.Info("Temperatura e desgaste", "Só aparecem quando o diagnóstico roda como administrador");
        }

        // ---------------------------------------------------------------- processos
        static void LerProcessos(Area a)
        {
            var antes = Tempos(null); var c = Stopwatch.StartNew(); Thread.Sleep(1000);
            var mem = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);   // memória, CPU, quantos
            var depois = Tempos(mem); double ms = c.Elapsed.TotalMilliseconds * Environment.ProcessorCount;
            foreach (var p in depois) { Tuple<string, double> v; if (antes.TryGetValue(p.Key, out v) && v.Item1 == p.Value.Item1) mem[p.Value.Item1][1] += Math.Max(0, 100 * (p.Value.Item2 - v.Item2) / ms); }
            var total = (double)Memoria().Total;
            a.Info("Processos abertos", mem.Sum(x => x.Value[2]).ToString("0"));
            var pesado = mem.OrderByDescending(x => x.Value[1]).FirstOrDefault();
            if (pesado.Value != null && pesado.Value[1] >= 50) a.Atencao("Processador ocupado", pesado.Key + " está usando " + pesado.Value[1].ToString("0", Br) + "%", "Se não for um jogo ou programa que você está usando, feche e abra de novo.", 5);
            else a.Ok("Processador", "Nenhum programa está ocupando demais");
            Encher(a.Tab("Mais memória agora", "Programa", "Memória", "Processador", "Processos"), mem.OrderByDescending(x => x.Value[0]).Take(12), x => 100 * x.Value[0] / total);
            Encher(a.Tab("Mais processador agora", "Programa", "Memória", "Processador", "Processos"), mem.Where(x => x.Value[1] >= 0.1).OrderByDescending(x => x.Value[1]).Take(8), x => x.Value[1]);
        }
        static void Encher(Tabela t, IEnumerable<KeyValuePair<string, double[]>> l, Func<KeyValuePair<string, double[]>, double> barra)
        {
            foreach (var x in l) { t.linhas.Add(new[] { x.Key, Tam(x.Value[0]), x.Value[1].ToString("0.0", Br) + "%", x.Value[2].ToString("0") }); t.barras.Add(Math.Round(Entre(barra(x)), 1)); }
        }
        static Dictionary<int, Tuple<string, double>> Tempos(Dictionary<string, double[]> soma)
        {
            var d = new Dictionary<int, Tuple<string, double>>();
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (p.Id == 0) continue;
                    if (soma != null) { double[] s; if (!soma.TryGetValue(p.ProcessName, out s)) soma[p.ProcessName] = s = new double[3]; s[0] += p.WorkingSet64; s[2]++; }
                    try { d[p.Id] = Tuple.Create(p.ProcessName, p.TotalProcessorTime.TotalMilliseconds); } catch { }   // processos protegidos não contam o tempo
                }
            return d;
        }

        // ---------------------------------------------------------------- inicialização
        static void LerInicializacao(Area a)
        {
            const string cv = @"SOFTWARE\Microsoft\Windows\CurrentVersion", ap = cv + @"\Explorer\StartupApproved\";
            var l = new List<Tuple<string, string, bool>>();
            foreach (var x in new[] { Tuple.Create(RegistryHive.CurrentUser, cv + @"\Run", "Run", "Sua conta"), Tuple.Create(RegistryHive.LocalMachine, cv + @"\Run", "Run", "Todas as contas"), Tuple.Create(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32", "Todas as contas") })
                using (var b = RegistryKey.OpenBaseKey(x.Item1, RegistryView.Registry64)) using (var k = b.OpenSubKey(x.Item2))
                    if (k != null) foreach (var n in k.GetValueNames().Where(n => n != "")) l.Add(Tuple.Create(n, x.Item4, Ligado(x.Item1, ap + x.Item3, n)));
            foreach (var x in new[] { Tuple.Create(Environment.SpecialFolder.Startup, RegistryHive.CurrentUser), Tuple.Create(Environment.SpecialFolder.CommonStartup, RegistryHive.LocalMachine) })
            {
                var p = Environment.GetFolderPath(x.Item1); if (p == "" || !Directory.Exists(p)) continue;
                foreach (var f in Directory.GetFiles(p).Select(Path.GetFileName).Where(f => !f.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))) l.Add(Tuple.Create(Path.GetFileNameWithoutExtension(f), "Pasta Inicializar", Ligado(x.Item2, ap + "StartupFolder", f)));
            }
            try { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); Tarefas(s.GetFolder("\\"), l); } catch { }
            int on = l.Count(x => x.Item3); var txt = Plural(on, "programa abre", "programas abrem") + " com o Windows";
            if (on > 15) a.Atencao("Ao ligar o PC", txt, "Desligue o que não precisa abrir sozinho, na Inicialização do OmniTune ou no Gerenciador de Tarefas.", 5); else a.Ok("Ao ligar o PC", txt);
            var t = a.Tab("Programas", "Nome", "Origem", "Situação");
            foreach (var x in l.OrderByDescending(x => x.Item3).ThenBy(x => x.Item1)) t.linhas.Add(new[] { x.Item1, x.Item2, x.Item3 ? "Ligado" : "Desligado" });
        }
        static bool Ligado(RegistryHive h, string chave, string nome) { var b = Reg(h, chave, nome) as byte[]; return b == null || b.Length == 0 || (b[0] & 1) == 0; }
        static void Tarefas(dynamic pasta, List<Tuple<string, string, bool>> l)
        {
            foreach (dynamic t in pasta.GetTasks(1))
                try { foreach (dynamic g in t.Definition.Triggers) if ((int)g.Type == 9 && (bool)g.Enabled) { l.Add(Tuple.Create((string)t.Name, "Tarefa agendada", (bool)t.Enabled)); break; } } catch { }
            foreach (dynamic f in pasta.GetFolders(0)) if (!string.Equals((string)f.Path, "\\Microsoft", StringComparison.OrdinalIgnoreCase)) Tarefas(f, l);
        }

        // ---------------------------------------------------------------- erros recentes
        class Evento { public DateTime Quando; public string Dado = ""; }
        static List<Evento> Eventos(string log, string filtro, int dias, int maximo, bool comDado = false)
        {
            var l = new List<Evento>();
            var q = new EventLogQuery(log, PathType.LogName, "*[System[(" + filtro + ") and TimeCreated[timediff(@SystemTime) <= " + (dias * 86400000L) + "]]]") { ReverseDirection = true };
            try
            {
                using (var r = new EventLogReader(q))
                    for (var e = r.ReadEvent(); e != null && l.Count < maximo; e = r.ReadEvent())
                        using (e) l.Add(new Evento { Quando = e.TimeCreated ?? DateTime.MinValue, Dado = comDado && e.Properties.Count > 0 ? Convert.ToString(e.Properties[0].Value) : "" });
            }
            catch (EventLogException) { }   // a origem nunca gravou nada neste PC
            return l;
        }

        static void LerEventos(Area a)
        {
            Func<string, string> de = n => "Provider[@Name='" + n + "']";
            Action<string, List<Evento>, string, string, int> por = (nome, l, vazio, fazer, pontos) =>
            {
                if (l.Count == 0) { a.Ok(nome, vazio); return; }
                var v = Plural(l.Count, "vez", "vezes") + " em 7 dias, a última em " + l[0].Quando.ToString("dd/MM HH:mm", Br);
                if (pontos >= 15) a.Problema(nome, v, fazer, pontos); else a.Atencao(nome, v, fazer, pontos);
            };
            por("Telas azuis", Eventos("System", de("Microsoft-Windows-WER-SystemErrorReporting") + " and EventID=1001", 7, 500), "Nenhuma", "Veja se coincide com um driver ou programa novo. Se repetir, teste a memória com o Diagnóstico de Memória do Windows.", 20);
            por("Desligamentos inesperados", Eventos("System", de("Microsoft-Windows-Kernel-Power") + " and EventID=41", 7, 500), "Nenhum", "O PC desligou sem encerrar o Windows. Pode ser queda de energia, aquecimento, fonte ou travamento.", 10);
            por("Erros de hardware (WHEA)", Eventos("System", de("Microsoft-Windows-WHEA-Logger") + " and (Level=1 or Level=2 or Level=3)", 7, 500), "Nenhum", "O processador, a memória ou a placa avisaram de erro. Tire overclock ou undervolt e confira as temperaturas.", 15);
            por("Falhas de disco", Eventos("System", "((" + de("disk") + " and (EventID=7 or EventID=11 or EventID=51 or EventID=153)) or (" + de("storahci") + " and EventID=129) or (" + de("stornvme") + " and EventID=129) or (" + de("Ntfs") + " and EventID=55) or (" + de("Microsoft-Windows-Ntfs") + " and EventID=55))", 7, 500), "Nenhuma", "O Windows teve dificuldade para ler um disco. Tenha uma cópia dos arquivos, confira o cabo e use Verificar o disco nos Reparos.", 8);
            por("Driver de vídeo reiniciado", Eventos("System", de("Display") + " and EventID=4101", 7, 500), "Nenhum", "O driver de vídeo parou e voltou. Atualize ou reinstale o driver da placa.", 5);

            var app = Eventos("Application", "(" + de("Application Error") + " and EventID=1000) or (" + de("Application Hang") + " and EventID=1002)", 7, 2000, true);
            var g = app.Where(x => x.Dado != "").GroupBy(x => x.Dado, StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Count()).ToList();
            if (g.Count == 0) { a.Ok("Programas que travaram", "Nenhum"); return; }
            var pior = g[0]; var txt = Plural(app.Count, "travamento", "travamentos") + " em 7 dias, " + pior.Count() + " de " + pior.Key;
            if (pior.Count() >= 5) a.Atencao("Programas que travaram", txt, string.Equals(pior.Key, "explorer.exe", StringComparison.OrdinalIgnoreCase) ? "O Explorer do Windows está fechando sozinho. Verifique os arquivos do Windows nos Reparos e desinstale extensões do menu de clique direito que não usa." : "Atualize ou reinstale " + pior.Key + ".", 3);
            else a.Info("Programas que travaram", txt);
            var t = a.Tab("Travamentos por programa", "Programa", "Vezes", "Último");
            foreach (var x in g.Take(20)) t.linhas.Add(new[] { x.Key, x.Count().ToString(), x.First().Quando.ToString("dd/MM HH:mm", Br) });
        }

        // ---------------------------------------------------------------- drivers
        static void LerDrivers(Area a)
        {
            // 22 = desligado de propósito; 24 e 45 = não está conectado. Nenhum dos três é defeito.
            var todos = Wmi(Cim, "SELECT Name,ConfigManagerErrorCode,PNPDeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode<>0");
            var ruins = todos.Where(x => !new[] { "22", "24", "45" }.Contains(T(x, "ConfigManagerErrorCode"))).ToList();
            int sem = ruins.Count(x => T(x, "ConfigManagerErrorCode") == "28"), outros = ruins.Count - sem;
            if (sem > 0) a.Atencao("Sem driver instalado", Plural(sem, "dispositivo", "dispositivos"), "Instale os drivers do site do fabricante da placa-mãe ou do notebook, começando pelo chipset.", 3);
            if (outros > 0) a.Atencao("Com erro", Plural(outros, "dispositivo", "dispositivos"), "Abra o Gerenciador de Dispositivos e atualize ou reinstale o que tem o sinal amarelo.", 5);
            if (ruins.Count == 0) a.Ok("Dispositivos", "Todos funcionando");
            if (todos.Count > ruins.Count) a.Info("Desligados ou não conectados", Plural(todos.Count - ruins.Count, "dispositivo", "dispositivos"));
            if (ruins.Count == 0) return;
            var t = a.Tab("Dispositivos com problema", "Dispositivo", "Problema", "Código do fabricante");
            foreach (var x in ruins)
            {
                string c = T(x, "ConfigManagerErrorCode"), n = T(x, "Name"); var id = Regex.Match(T(x, "PNPDeviceID"), @"^[^\\]+\\[^\\&]+(&(DEV|PID)_[0-9A-Fa-f]+)?").Value;   // sem o número de série
                t.linhas.Add(new[] { n == "" ? "Dispositivo desconhecido" : n, c == "28" ? "Sem driver" : c == "10" ? "Não iniciou" : c == "31" || c == "39" ? "Driver com defeito" : c == "43" ? "Parou por erro" : "Erro " + c, id });
            }
        }

        // ---------------------------------------------------------------- segurança
        static void LerSeguranca(Area a)
        {
            List<Dictionary<string, object>> av = null;
            try { av = Wmi(@"root\SecurityCenter2", "SELECT displayName,productState FROM AntiVirusProduct"); } catch { }
            if (av == null) a.Info("Antivírus", "Este Windows não informa");
            else
            {
                // productState: o byte do meio diz se está ligado; o último, se as definições estão em dia
                var ativos = av.Where(x => ((int)N(x, "productState") >> 12 & 0xF) == 1).ToList();
                if (ativos.Count == 0) a.Problema("Antivírus", av.Count == 0 ? "Nenhum encontrado" : string.Join(", ", av.Select(x => T(x, "displayName"))) + " desligado", "Ligue a proteção em Segurança do Windows.", 25);
                foreach (var x in ativos) if (((int)N(x, "productState") & 0xFF) == 0) a.Ok("Antivírus", T(x, "displayName") + " ligado e atualizado"); else a.Atencao("Antivírus", T(x, "displayName") + " desatualizado", "Abra o antivírus e atualize as definições.", 10);
            }
            var fw = Tentar(@"root\StandardCimv2", "SELECT Name,Enabled FROM MSFT_NetFirewallProfile"); var off = fw.Where(x => T(x, "Enabled") != "1").Select(x => Perfil(T(x, "Name"))).ToList();
            if (fw.Count == 0) a.Info("Firewall", "Não foi possível ler");
            else if (off.Count == 0) a.Ok("Firewall", "Ligado em todas as redes");
            else a.Atencao("Firewall", "Desligado em: " + string.Join(", ", off), "Ligue em Segurança do Windows, a não ser que outro firewall esteja no lugar.", 15);
            var uac = Reg(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
            if (uac is int && (int)uac == 0) a.Atencao("Aviso de administrador (UAC)", "Desligado", "Sem ele, qualquer programa muda o sistema sem perguntar. Ligue nas configurações de Controle de Conta de Usuário.", 10); else a.Ok("Aviso de administrador (UAC)", "Ligado");
        }
        static string Perfil(string n) { return n == "Domain" ? "redes de trabalho" : n == "Private" ? "redes particulares" : "redes públicas"; }

        // ---------------------------------------------------------------- atualizações
        static void LerAtualizacoes(Area a)
        {
            var l = new List<Tuple<DateTime, string, string>>();
            foreach (var x in Wmi(Cim, "SELECT HotFixID,InstalledOn,Description FROM Win32_QuickFixEngineering"))
            {
                DateTime d; long h; var s = T(x, "InstalledOn");   // mês/dia/ano, ou um número em hexadecimal em alguns Windows
                if (DateTime.TryParse(s, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out d)) l.Add(Tuple.Create(d, T(x, "HotFixID"), T(x, "Description")));
                else if (s.Length == 16 && long.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h)) l.Add(Tuple.Create(DateTime.FromFileTime(h), T(x, "HotFixID"), T(x, "Description")));
            }
            l = l.OrderByDescending(x => x.Item1).ToList();
            if (l.Count == 0) a.Info("Última atualização", "Não foi possível ler");
            else
            {
                int dias = (int)(DateTime.Today - l[0].Item1).TotalDays; var v = l[0].Item2 + " em " + Dia(l[0].Item1) + (dias > 0 ? ", há " + Plural(dias, "dia", "dias") : "");
                if (dias > 90) a.Problema("Última atualização", v, "O Windows está sem correções de segurança há muito tempo. Abra o Windows Update e procure atualizações.", 20);
                else if (dias > 45) a.Atencao("Última atualização", v, "Abra o Windows Update e procure atualizações.", 10); else a.Ok("Última atualização", v);
            }
            var falhas = Eventos("System", "Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and EventID=20", 7, 500);
            if (falhas.Count > 0) a.Atencao("Atualizações que falharam", Plural(falhas.Count, "falha", "falhas") + " em 7 dias", "Reinicie e tente de novo. Se continuar, libere espaço no disco do Windows e use Reparar a base do Windows nos Reparos.", 5); else a.Ok("Atualizações que falharam", "Nenhuma em 7 dias");
            if (ExisteChave(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) a.Atencao("Reinício", "Há atualização esperando o PC reiniciar", "Reinicie quando puder.", 5); else a.Ok("Reinício", "Nenhum pendente");
            var t = a.Tab("Atualizações instaladas", "Código", "Data", "Tipo");
            foreach (var x in l.Take(20)) t.linhas.Add(new[] { x.Item2, Dia(x.Item1), x.Item3 == "Security Update" ? "Segurança" : x.Item3 == "Update" ? "Atualização" : x.Item3 });
        }

        // ---------------------------------------------------------------- rede
        static void LerRede(Area a)
        {
            var t = a.Tab("Adaptadores ligados", "Nome", "Tipo", "Velocidade", "IP", "Roteador", "DNS"); string roteador = null; bool ativa = false;
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback && x.NetworkInterfaceType != NetworkInterfaceType.Tunnel))
            {
                var p = n.GetIPProperties(); var gw = p.GatewayAddresses.Select(x => x.Address).FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork && x.ToString() != "0.0.0.0");
                bool fio = n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211; double mb = n.Speed / 1e6;
                t.linhas.Add(new[] { n.Name, fio ? "Cabo ou virtual" : "Wi-Fi", mb >= 1000 ? (mb / 1000).ToString("0.#", Br) + " Gb/s" : mb.ToString("0", Br) + " Mb/s",
                    string.Join(", ", p.UnicastAddresses.Where(x => x.Address.AddressFamily == AddressFamily.InterNetwork).Select(x => x.Address.ToString())), gw == null ? "" : gw.ToString(), string.Join(", ", p.DnsAddresses.Where(x => x.AddressFamily == AddressFamily.InterNetwork).Select(x => x.ToString())) });
                if (gw == null || roteador != null) continue;
                roteador = gw.ToString(); ativa = true;
                if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet && mb > 0 && mb <= 100) a.Atencao("Velocidade do cabo", mb.ToString("0", Br) + " Mb/s", "A placa pode estar limitada pelo cabo ou pelo roteador. Teste outro cabo (Cat 5e ou melhor).", 3);
            }
            if (!ativa) { a.Atencao("Conexão", "Nenhuma rede com roteador", "Confira o cabo ou o Wi-Fi.", 10); return; }
            Pingar(a, "Resposta do roteador", roteador, 20, "O roteador está demorando. No Wi-Fi, chegue mais perto ou use a faixa de 5 GHz.");
            Pingar(a, "Resposta da internet", "1.1.1.1", 100, "A internet está lenta para responder. Reinicie o roteador e, se continuar, fale com a operadora.");
        }
        static void Pingar(Area a, string nome, string ip, int limite, string fazer)
        {
            var ms = new List<long>(); const int vezes = 4;
            using (var p = new Ping()) for (int i = 0; i < vezes; i++) { try { var r = p.Send(ip, 1000); if (r.Status == IPStatus.Success) ms.Add(r.RoundtripTime); } catch (PingException) { } }
            if (ms.Count == 0) { a.Info(nome, "Sem resposta de " + ip + ". Algumas redes bloqueiam este teste."); return; }
            int perda = 100 * (vezes - ms.Count) / vezes; var v = ms.Average().ToString("0", Br) + " ms" + (perda > 0 ? ", " + perda + "% perdido" : "");
            if (perda > 0 || ms.Average() > limite) a.Atencao(nome, v, fazer, 3); else a.Ok(nome, v);
        }

        // ---------------------------------------------------------------- serviços
        static void LerServicos(Area a)
        {
            var l = Wmi(Cim, "SELECT Name,DisplayName,State,StartMode,ExitCode FROM Win32_Service");
            a.Info("Serviços funcionando", l.Count(x => T(x, "State") == "Running") + " de " + l.Count);
            // Automático, parado e com código de erro. 1077 = ainda não precisou abrir.
            var f = l.Where(x => T(x, "StartMode") == "Auto" && T(x, "State") == "Stopped" && T(x, "ExitCode") != "0" && T(x, "ExitCode") != "1077").ToList();
            if (f.Count == 0) { a.Ok("Serviços que falharam", "Nenhum"); return; }
            a.Atencao("Serviços que falharam", Plural(f.Count, "serviço não abriu", "serviços não abriram"), "Se for de um programa que você não usa mais, desinstale. Se usa, reinstale ou atualize.", 3);
            var t = a.Tab("Não abriram", "Serviço", "Nome interno", "Código");
            foreach (var x in f) t.linhas.Add(new[] { T(x, "DisplayName"), T(x, "Name"), T(x, "ExitCode") });
        }

        // ---------------------------------------------------------------- bateria
        static void LerBateria(Area a)
        {
            var b = Tentar(Cim, "SELECT EstimatedChargeRemaining FROM Win32_Battery");
            if (b.Count == 0) { a.Info("Bateria", "Este PC não tem bateria"); return; }
            a.Info("Carga agora", T(b[0], "EstimatedChargeRemaining") + "%");
            double fabrica = Tentar(Bruto, "SELECT DesignedCapacity FROM BatteryStaticData").Sum(x => N(x, "DesignedCapacity")), hoje = Tentar(Bruto, "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity").Sum(x => N(x, "FullChargedCapacity"));
            if (fabrica <= 0 || hoje <= 0) { a.Info("Capacidade", "A bateria não informa"); return; }
            double s = Entre(100 * hoje / fabrica); var v = s.ToString("0", Br) + "% da capacidade de fábrica";
            (s < 50 ? a.Atencao("Capacidade", v, "A bateria está gasta. Considere trocar.", 10) : s < 70 ? a.Atencao("Capacidade", v, "A bateria já dura bem menos que quando era nova.", 3) : a.Ok("Capacidade", v)).uso = Math.Round(s, 1);
        }

        // ---------------------------------------------------------------- programas instalados
        static void LerProgramas(Area a)
        {
            var l = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase); const string un = @"\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (var x in new[] { Tuple.Create(RegistryHive.LocalMachine, "SOFTWARE" + un), Tuple.Create(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node" + un), Tuple.Create(RegistryHive.CurrentUser, "SOFTWARE" + un) })
                using (var b = RegistryKey.OpenBaseKey(x.Item1, RegistryView.Registry64)) using (var k = b.OpenSubKey(x.Item2))
                    if (k != null) foreach (var s in k.GetSubKeyNames())
                        try
                        {
                            using (var p = k.OpenSubKey(s))
                            {
                                var n = Convert.ToString(p.GetValue("DisplayName")).Trim(); if (n == "" || Convert.ToString(p.GetValue("SystemComponent")) == "1" || p.GetValue("ParentKeyName") != null) continue;
                                DateTime d; var dt = DateTime.TryParseExact(Convert.ToString(p.GetValue("InstallDate")), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? Dia(d) : "";
                                var v = Convert.ToString(p.GetValue("DisplayVersion")).Trim(); l[n + "|" + v] = new[] { n, v, Convert.ToString(p.GetValue("Publisher")).Trim(), dt };
                            }
                        }
                        catch (System.Security.SecurityException) { }
            a.Info("Instalados", Plural(l.Count, "programa", "programas"));
            a.Tab("Lista", "Programa", "Versão", "Editor", "Instalado em").linhas.AddRange(l.Values.OrderBy(x => x[0], StringComparer.CurrentCultureIgnoreCase));
        }
    }
}
'@
    $r = [OmniTune.Diagnostico.Coletor]::Gerar('Coletor do OmniTune')
    $nome = 'Diagnostico-' + ($r.pc -replace '[^\w-]', '_') + '-' + (Get-Date -Format 'yyyyMMddHHmm') + '.json'
    $json = [OmniTune.Diagnostico.Coletor]::Json($r)
    $salvo = $null
    # Ao lado deste arquivo; se não der (pen drive protegido), na Área de Trabalho
    foreach ($pasta in (Split-Path -Parent $env:OT_ARQUIVO), [Environment]::GetFolderPath('Desktop')) {
        try { $alvo = Join-Path $pasta $nome; [IO.File]::WriteAllText($alvo, $json, (New-Object Text.UTF8Encoding $false)); $salvo = $alvo; break } catch { }
    }
    if (-not $salvo) { throw 'Não foi possível salvar o arquivo nesta pasta nem na Área de Trabalho.' }
    Write-Host ''
    Write-Host ('  Nota do PC: ' + $r.nota + ' de 100. ' + $r.frase + '.') -ForegroundColor Cyan
    foreach ($a in $r.areas) { foreach ($i in $a.itens) { if ($i.fazer) { Write-Host ('   - ' + $a.nome + ': ' + $i.nome + ', ' + $i.valor) } } }
    Write-Host ''
    Write-Host '  Relatório salvo em:' -ForegroundColor Green
    Write-Host ('  ' + $salvo)
    Write-Host ''
    Write-Host '  Para ver o painel, abra https://sssandoval.github.io/omnitune/ e escolha esse arquivo.'
    Write-Host '  O arquivo contém o nome do PC, o do usuário e os programas instalados.' -ForegroundColor Yellow
    Write-Host ''
}
catch {
    Write-Host ''
    Write-Host ('  Não foi possível fazer o diagnóstico: ' + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
