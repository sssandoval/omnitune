using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("OmniAdmin")]
[assembly: AssemblyProduct("OmniAdmin")]
[assembly: AssemblyDescription("OmniAdmin - suporte de TI")]
[assembly: AssemblyCompany("Lucas Sandoval Maioli")]
[assembly: AssemblyCopyright("Lucas Sandoval Maioli")]
[assembly: AssemblyVersion(OmniAdmin.App.VersaoNumerica)]
[assembly: AssemblyFileVersion(OmniAdmin.App.VersaoNumerica)]
[assembly: AssemblyInformationalVersion(OmniAdmin.App.Versao)]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

namespace OmniAdmin
{
    // Compatibilidade: as instalações antigas (versão por data) procuram a primeira linha "Versao = ..." deste
    // arquivo para saber se há atualização. Esta linha faz elas enxergarem a 1.0 como mais nova.
    // Versao = "2026.12.31.1"
    public static partial class App
    {
        // Versão: 1.0, 1.0.1, 1.0.2... (cada alteração soma no último número; uma release nova sobe para 1.1, 1.2...)
        public const string Versao = "1.2.3";
        public const string VersaoNumerica = "1.2.3.0";
        public static readonly string PastaDados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OmniAdmin");
        public static readonly string ArquivoErro = Path.Combine(PastaDados, "erro.log");

        public static void Log(string texto)
        {
            try
            {
                Directory.CreateDirectory(PastaDados);
                File.AppendAllText(ArquivoErro, DateTime.Now.ToString("s") + "  " + texto + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        // Número do build do Windows (22000+ = Windows 11)
        static int build = -1;
        public static int BuildWindows
        {
            get
            {
                if (build >= 0) return build;
                build = 0;
                try
                {
                    var v = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0") as string;
                    int.TryParse(v, out build);
                }
                catch { }
                return build;
            }
        }
        public static bool EhWindows11 { get { return BuildWindows >= 22000; } }
    }

    // ---------------------------------------------------------------- utilidades de interface
    public static class Ui
    {
        static readonly Assembly asm = typeof(Ui).Assembly;

        public static Stream Recurso(string nome)
        {
            var s = asm.GetManifestResourceStream(nome);
            if (s == null) throw new Exception("Recurso interno não encontrado: " + nome);
            return s;
        }

        public static string Texto(string nome)
        {
            using (var r = new StreamReader(Recurso(nome), Encoding.UTF8)) return r.ReadToEnd();
        }

        // Carrega um XAML embutido (ex.: "PaginaSessoes.xaml")
        public static T Carregar<T>(string arquivo) where T : class
        {
            try { return (T)XamlReader.Parse(Texto("xaml/" + arquivo)); }
            catch (Exception ex) { throw new Exception("Erro ao montar a tela " + arquivo + ": " + ex.Message, ex); }
        }

        public static T Achar<T>(FrameworkElement raiz, string nome) where T : class
        {
            var o = raiz.FindName(nome) as T;
            if (o == null) throw new Exception("Controle '" + nome + "' não encontrado.");
            return o;
        }

        public static Color Cor(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Colors.Magenta; }
        }

        public static SolidColorBrush Pincel(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static SolidColorBrush Pincel(string hex) { return Pincel(Cor(hex)); }
        public static Color ComAlfa(Color c, double alfa) { return Color.FromArgb((byte)Math.Max(0, Math.Min(255, Math.Round(alfa * 255))), c.R, c.G, c.B); }

        public static Color Misturar(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(255,
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static double Luminancia(Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0; }
        public static string Hex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        public static Brush Pegar(string chave) { return Application.Current.Resources[chave] as Brush; }

        static BitmapImage logo;
        public static BitmapImage Logo
        {
            get
            {
                if (logo != null) return logo;
                var b = new BitmapImage();
                b.BeginInit();
                b.StreamSource = Recurso("res/logo256.png");
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.EndInit();
                b.Freeze();
                logo = b;
                return logo;
            }
        }

        public static string Tamanho(double b)
        {
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            if (b >= 1099511627776.0) return (b / 1099511627776.0).ToString("N2", pt) + " TB";
            if (b >= 1073741824.0) return (b / 1073741824.0).ToString("N1", pt) + " GB";
            if (b >= 1048576.0) return (b / 1048576.0).ToString("N1", pt) + " MB";
            if (b >= 1024.0) return (b / 1024.0).ToString("N0", pt) + " KB";
            return b.ToString("N0", pt) + " bytes";
        }

        public static string SemAcento(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var n = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var ch in n) if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return sb.ToString().ToLowerInvariant();
        }

        // Texto de dica (placeholder) que some quando a caixa tem texto
        public static void Dica(TextBox caixa, TextBlock dica)
        {
            if (dica == null || caixa == null) return;
            // Alinha a dica exatamente onde o texto começa (padding + borda + o recuo do cursor),
            // para o cursor piscando não ficar em cima da primeira letra
            Action alinhar = () =>
            {
                if (VisualTreeHelper.GetParent(dica) != VisualTreeHelper.GetParent(caixa) || caixa.ActualWidth <= 0) return;
                var m = dica.Margin;
                double esq = caixa.Margin.Left + caixa.Padding.Left + caixa.BorderThickness.Left + 4;
                dica.Margin = new Thickness(esq, m.Top, m.Right, m.Bottom);
                dica.HorizontalAlignment = HorizontalAlignment.Left;
            };
            caixa.Loaded += (s, e) => alinhar();
            if (caixa.IsLoaded) alinhar();
            Action atualiza = () => dica.Visibility = string.IsNullOrEmpty(caixa.Text) ? Visibility.Visible : Visibility.Collapsed;
            caixa.TextChanged += (s, e) => atualiza();
            atualiza();
        }

        public static void Abrir(string arquivo, string argumentos = null)
        {
            try
            {
                var psi = new ProcessStartInfo(arquivo) { UseShellExecute = true };
                if (!string.IsNullOrEmpty(argumentos)) psi.Arguments = argumentos;
                Process.Start(psi);
            }
            catch (Exception ex) { Dialogo.Aviso("Não foi possível abrir", ex.Message); }
        }

        public static TextBlock Glifo(string g, double tamanho, Brush cor)
        {
            var t = new TextBlock { Text = g, FontSize = tamanho, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            t.FontFamily = (FontFamily)Application.Current.Resources["Icones"];
            if (cor != null) t.Foreground = cor;
            return t;
        }

        public static void Recurso(FrameworkElement el, DependencyProperty p, string chave) { el.SetResourceReference(p, chave); }
    }

    // ---------------------------------------------------------------- JSON simples
    public static class Json
    {
        static readonly JavaScriptSerializer js = new JavaScriptSerializer();
        public static T Ler<T>(string arquivo) where T : class
        {
            try { if (File.Exists(arquivo)) return js.Deserialize<T>(File.ReadAllText(arquivo, Encoding.UTF8)); }
            catch (Exception ex) { App.Log("JSON " + arquivo + ": " + ex.Message); }
            return null;
        }
        public static Dictionary<string, object> LerDicionario(string arquivo)
        {
            try { if (File.Exists(arquivo)) return js.DeserializeObject(File.ReadAllText(arquivo)) as Dictionary<string, object>; }
            catch (Exception ex) { App.Log("JSON " + arquivo + ": " + ex.Message); }
            return null;
        }
        // Reindenta um JSON (2 espaços)
        public static string Bonito(string json)
        {
            var sb = new StringBuilder(); int n = 0; bool str = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (str) { sb.Append(c); if (c == '\\' && i + 1 < json.Length) { sb.Append(json[++i]); } else if (c == '"') str = false; continue; }
                switch (c)
                {
                    case '"': str = true; sb.Append(c); break;
                    case '{': case '[': sb.Append(c); n++; sb.Append("\r\n").Append(new string(' ', n * 2)); break;
                    case '}': case ']': n = Math.Max(0, n - 1); sb.Append("\r\n").Append(new string(' ', n * 2)).Append(c); break;
                    case ',': sb.Append(c).Append("\r\n").Append(new string(' ', n * 2)); break;
                    case ':': sb.Append(": "); break;
                    default: if (!char.IsWhiteSpace(c)) sb.Append(c); break;
                }
            }
            return Regex.Replace(sb.ToString(), @"([\[{])\s*\r\n\s*([\]}])", "$1$2");
        }

        public static void Gravar(string arquivo, object dados)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(arquivo));
                File.WriteAllText(arquivo, js.Serialize(dados), Encoding.UTF8);
            }
            catch (Exception ex) { App.Log("Gravar " + arquivo + ": " + ex.Message); }
        }
    }

    // ---------------------------------------------------------------- configuração
    public class DadosConfig
    {
        public string ArquivoPcs = "";
        public int MaxParalelo = 25;
        public int TimeoutPortaMs = 800;
        public int TimeoutQuserSeg = 10;
        public bool PararAoEncontrar = false;
        public string UltimoUsuario = "";
        public bool AvisoIlhaMostrado = false;
        public bool BoasVindas = false;
        public string DiscoSenhaHash = "";
        // Mesmos nomes do config.json do OmniAdmin em PowerShell (importados na primeira vez)
        public string VncExe = "";
        public int VncPorta = 5900;
        public string VncNome1 = "Senha 1", VncSenha1 = "", VncNome2 = "Senha 2", VncSenha2 = "";
        public bool VncTelaCheia = false;
        public bool ImpTesteSpooler = true;
        public int SaudeDisco = 10, SaudeDias = 14, SaudeFila = 10;
        public string SoftCaminhoApp = "";   // (removido: caminho interno)
        public bool SoftAtivacao = false;
        public string PapelImagem = "", PapelDestino = @"C:\HM\HM.jpg", PapelBgExe = @"C:\HM\Bginfo.exe", PapelBgi = @"C:\HM\HM.bgi";
        public bool PapelBginfo = true;
        public string PastaAtualizacao = "";
        public bool AtualizarAoAbrir = false;
        public string FtOrigem = "", FtDestino = "";
        public Dictionary<string, string> VncPorPc = new Dictionary<string, string>();
        public bool ImportouPs = false;
        public bool SalvarRelatorio = true;
        public string ChatProvedor = "gemini", ChatChave = "", ChatModelo = "";
        public string ChaveGemini = "", ChaveGroq = "";
        // GLPI (painel de chamados na ilha)
        public string GlpiUrl = "";   // (removido: endereço interno)
        public bool GlpiAtivo = true, GlpiAvisar = true, GlpiSom = true;
        public int GlpiMinutos = 3, GlpiHorasPrazo = 4;
        public string GlpiOrdem = "recentes", GlpiStatus = "";
        public string PrimeiroNomeAd = "";
        // Comandos de voz
        public bool VozAtiva = false, VozUsarPalavra = false, VozResponder = true, VozConsentiu = false, VozContinuo = false, VozOnline = true;
        public string VozPalavra = "omni", VozConfianca = "media", VozNivel = "auto";
        public List<string> VozAprendidas = new List<string>();
        public string VozModoEscuta = "atalho", VozAtalho = "ctrl+alt+space";
        public bool VozMigrouAtalho = false;
        public string VozMotor = "groq";
        public bool VozMigrouMotor = false;
        public string VozFala = "gemini", VozFalaNome = "Kore";
        public string VozRespChamar = "", VozRespFeito = "";
        public string VozSensibilidade = "media";
        public bool VozLimpou = false;
        public int PrestTabsCelEmail = 3, PrestTabsEmailCpf = 1, PrestTabsCepCns = 7;
        public bool PrestDigitarCep = false, PrestAdicionais = true, PrestCliqueAposGravar = true;
        public string PrestPosEspec = "", PrestPosHabil = "", PrestPosGravar = "";
        public string PrestPosFechar = "", PrestPosArquivo = "", PrestPosAbrir = "", PrestPosUsuarios = "", PrestPosCadastro = "", PrestPosBuscar = "", PrestPosNovo = "", PrestPosIdent = "";
        public bool PrestUsuario = true;
        public int PrestEspera = 700;
        public string RedePos1 = "", RedePos2 = "", RedePos3 = "", RedePos4 = "", RedePos5 = "", RedeBusca = "criar", RedeTitulo = "", RedeDescricao = "";
        public int RedeTabs = 5, RedeEspera = 600;
        public List<int> GlpiVistos = new List<int>(), GlpiVistosMeus = new List<int>();
        // Widgets da ilha
        public bool WidgetClima = true, WidgetSistema = true, WidgetChamados = true;
        public string ClimaCidade = "São José do Rio Preto";
        public double ClimaLat = -20.8113, ClimaLon = -49.3758;
        public Dictionary<string, string> ImpPorPc = new Dictionary<string, string>();
    }

    public static class Config
    {
        public static DadosConfig Atual = new DadosConfig();
        static string Arquivo { get { return Path.Combine(App.PastaDados, "config.json"); } }

        public static void Carregar()
        {
            var c = Json.Ler<DadosConfig>(Arquivo);
            bool novo = c == null;
            if (novo) c = new DadosConfig();
            if (novo || !c.ImportouPs)
            {
                // Aproveita a configuração do OmniAdmin em PowerShell (na 1ª vez tudo; depois só o que a versão nativa ainda não tinha)
                var antigo = Json.LerDicionario(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BuscarSessaoUsuario", "config.json"));
                if (antigo != null)
                {
                    var jaTinha = new HashSet<string> { "ArquivoPcs", "MaxParalelo", "TimeoutPortaMs", "TimeoutQuserSeg", "PararAoEncontrar", "UltimoUsuario", "AvisoIlhaMostrado", "BoasVindas" };
                    object v;
                    if (novo && antigo.TryGetValue("Arquivo", out v) && v is string) c.ArquivoPcs = (string)v;
                    foreach (var f in typeof(DadosConfig).GetFields())
                    {
                        if (!novo && jaTinha.Contains(f.Name)) continue;
                        if (!antigo.TryGetValue(f.Name, out v) || v == null) continue;
                        try
                        {
                            if (f.FieldType == typeof(string)) { if (v is string && ((string)v).Length > 0) f.SetValue(c, v); }
                            else if (f.FieldType == typeof(int)) f.SetValue(c, Num(v, (int)f.GetValue(c)));
                            else if (f.FieldType == typeof(bool) && v is bool) f.SetValue(c, v);
                        }
                        catch { }
                    }
                    if (c.VncSenha1 == "" && antigo.TryGetValue("VncSenha", out v) && v is string) c.VncSenha1 = (string)v;
                    var vp = Json.LerDicionario(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BuscarSessaoUsuario", "vnc_pcs.json"));
                    if (vp != null) foreach (var kv in vp) if (kv.Value != null) c.VncPorPc[kv.Key] = kv.Value.ToString();
                }
                c.ImportouPs = true;
                Atual = c;
                if (!novo) Salvar();
            }
            if (string.IsNullOrWhiteSpace(c.ArquivoPcs))
                c.ArquivoPcs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "hosts_pcs.txt");
            c.MaxParalelo = Math.Max(1, Math.Min(200, c.MaxParalelo));
            c.TimeoutPortaMs = Math.Max(100, Math.Min(10000, c.TimeoutPortaMs));
            c.TimeoutQuserSeg = Math.Max(1, Math.Min(120, c.TimeoutQuserSeg));
            // Chat IA: a chave única antiga vai para o provedor que estava em uso
            if (!string.IsNullOrEmpty(c.ChatChave))
            {
                if (c.ChatProvedor == "gemini" && c.ChaveGemini == "") c.ChaveGemini = c.ChatChave;
                else if (c.ChatProvedor == "groq" && c.ChaveGroq == "") c.ChaveGroq = c.ChatChave;
                c.ChatChave = "";
            }
            if (c.ChatProvedor != "groq" && c.ChatProvedor != "pollinations") c.ChatProvedor = "gemini";
            // os comandos de voz passaram a usar o "aperte e fale" por padrão (bem mais confiável que a palavra de ativação)
            if (!c.VozMigrouAtalho) { c.VozModoEscuta = "atalho"; c.VozMigrouAtalho = true; }
            if (!c.VozMigrouMotor) { c.VozMotor = "groq"; c.VozMigrouMotor = true; }
            // configurações de voz enxutas: reconhecimento sempre pelo Windows; voz natural só se já tiver a chave do Gemini
            if (!c.VozLimpou) { c.VozMotor = "windows"; if (string.IsNullOrWhiteSpace(c.ChaveGemini)) c.VozFala = "windows"; c.VozLimpou = true; }
            Atual = c;
        }

        static int Num(object v, int padrao)
        {
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch { return padrao; }
        }

        public static void Salvar() { Json.Gravar(Arquivo, Atual); }

        // Lê a lista de PCs: um por linha, ignora vazias, comentários e repetidos
        public static List<string> LerPcs(out string erro)
        {
            erro = null;
            var l = new List<string>();
            try
            {
                if (!File.Exists(Atual.ArquivoPcs)) { erro = "Arquivo não encontrado: " + Atual.ArquivoPcs; return l; }
                var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var linha in File.ReadAllLines(Atual.ArquivoPcs, Encoding.Default))
                {
                    var t = linha.Trim().Trim('﻿');
                    if (t.Length == 0 || t.StartsWith("#") || t.StartsWith(";")) continue;
                    t = t.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)[0];
                    if (vistos.Add(t)) l.Add(t);
                }
            }
            catch (Exception ex) { erro = ex.Message; }
            return l;
        }
    }

    // ---------------------------------------------------------------- iniciar com o Windows (só a ilha)
    public static class Inicializacao
    {
        const string Chave = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Nome = "OmniAdmin";
        public static string Exe
        {
            get
            {
                try
                {
                    var f = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                    var n = System.IO.Path.GetFileName(f).ToLowerInvariant();
                    return n.EndsWith(".exe") && n != "powershell.exe" && n != "pwsh.exe" && n != "powershell_ise.exe" ? f : null;
                }
                catch { return null; }
            }
        }
        // Pasta do pacote quando aberto pelo "Abrir sem exe" (o Abrir.ps1 avisa por variável de ambiente)
        public static string Kit
        {
            get
            {
                var k = Environment.GetEnvironmentVariable("OMNIADMIN_KIT");
                return !string.IsNullOrEmpty(k) && System.IO.File.Exists(System.IO.Path.Combine(k, "codigo", "Abrir.ps1")) ? k : null;
            }
        }
        public static bool Disponivel { get { return Exe != null || Kit != null; } }

        // Programa + argumentos para abrir junto com o Windows
        static string[] Alvo
        {
            get
            {
                if (Exe != null) return new[] { Exe, "--windows", System.IO.Path.GetDirectoryName(Exe) };
                if (Kit != null)
                {
                    var ps = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
                    return new[] { ps, "-NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass -File \"" + System.IO.Path.Combine(Kit, "codigo", "Abrir.ps1") + "\" --windows", Kit };
                }
                return null;
            }
        }
        static string Atalho { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "OmniAdmin.lnk"); } }

        public static bool Ativo
        {
            get
            {
                if (System.IO.File.Exists(Atalho)) return true;
                try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Chave)) return k != null && k.GetValue(Nome) != null; }
                catch { return false; }
            }
        }

        // Liga/desliga. Usa um atalho na pasta Inicializar do Windows (funciona mesmo quando a política da empresa
        // bloqueia a chave Run); se não der para criar o atalho, usa a chave Run. Também tira o "Desabilitado"
        // que o Gerenciador de Tarefas grava quando alguém desliga a inicialização por lá.
        public static bool Definir(bool ligar)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Chave)) k.DeleteValue(Nome, false);
                try { if (System.IO.File.Exists(Atalho)) System.IO.File.Delete(Atalho); } catch { }
                if (!ligar) { App.Log("Inicialização com o Windows desligada"); return true; }
                var alvo = Alvo;
                if (alvo == null) return false;
                bool ok = false;
                try
                {
                    var tipo = Type.GetTypeFromProgID("WScript.Shell");
                    dynamic sh = Activator.CreateInstance(tipo);
                    dynamic lnk = sh.CreateShortcut(Atalho);
                    lnk.TargetPath = alvo[0];
                    lnk.Arguments = alvo[1];
                    lnk.WorkingDirectory = alvo[2];
                    lnk.WindowStyle = Exe != null ? 1 : 7;
                    lnk.Description = "OmniAdmin";
                    if (Exe != null) lnk.IconLocation = Exe + ",0";
                    lnk.Save();
                    ok = System.IO.File.Exists(Atalho);
                }
                catch (Exception ex) { App.Log("Inicializacao (atalho): " + ex.Message); }
                if (!ok)
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Chave))
                        k.SetValue(Nome, "\"" + alvo[0] + "\" " + alvo[1]);
                }
                Liberar("Run", Nome);
                Liberar("StartupFolder", "OmniAdmin.lnk");
                App.Log("Inicialização com o Windows ligada (" + (ok ? "atalho em " + Atalho : "chave Run") + "): " + alvo[0] + " " + alvo[1]);
                return true;
            }
            catch (Exception ex) { App.Log("Inicializacao: " + ex.Message); return false; }
        }

        static void Liberar(string grupo, string valor)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\" + grupo))
                    k.SetValue(valor, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, Microsoft.Win32.RegistryValueKind.Binary);
            }
            catch { }
        }

        // A cada abertura: se estiver ligada, regrava apontando para a pasta atual
        // (cada versão nova extraída em outra pasta deixava o atalho apontando para a pasta antiga)
        public static void Conferir()
        {
            try { if (Ativo && Disponivel) Definir(true); } catch (Exception ex) { App.Log("Inicializacao conferir: " + ex.Message); }
        }
    }

    // ---------------------------------------------------------------- diálogo próprio na janela principal
    public static class Dialogo
    {
        static System.Windows.Threading.DispatcherFrame quadro;
        static bool resposta;
        static Grid overlay; static Border bola; static TextBlock icone, titulo, texto; static Button sim, nao;

        public static void Ligar(FrameworkElement raiz)
        {
            overlay = Ui.Achar<Grid>(raiz, "overlayDialogo");
            bola = Ui.Achar<Border>(raiz, "dlgBola");
            icone = Ui.Achar<TextBlock>(raiz, "dlgIcone");
            titulo = Ui.Achar<TextBlock>(raiz, "dlgTitulo");
            texto = Ui.Achar<TextBlock>(raiz, "dlgTexto");
            sim = Ui.Achar<Button>(raiz, "dlgSim");
            nao = Ui.Achar<Button>(raiz, "dlgNao");
            sim.Click += (s, e) => { resposta = true; if (quadro != null) quadro.Continue = false; };
            nao.Click += (s, e) => { resposta = false; if (quadro != null) quadro.Continue = false; };
        }

        // tipo: info | aviso | perigo | ok
        public static bool Mostrar(string tit, string txt, string tipo = "info", string textoSim = "OK", string textoNao = null)
        {
            if (overlay == null || !Janelas.PrincipalVisivel)
            {
                try { return JanelaMac.Pergunta(tit, txt, tipo, textoNao == null ? textoSim : (textoSim == "OK" ? "Sim" : textoSim), textoNao); }
                catch
                {
                    var r = MessageBox.Show(txt, tit, textoNao == null ? MessageBoxButton.OK : MessageBoxButton.YesNo,
                        tipo == "perigo" ? MessageBoxImage.Warning : MessageBoxImage.Information);
                    return r == MessageBoxResult.OK || r == MessageBoxResult.Yes;
                }
            }
            string chave = "Destaque", g = "";
            if (tipo == "aviso") { chave = "Amarelo"; g = ""; }
            else if (tipo == "perigo") { chave = "Vermelho"; g = ""; }
            else if (tipo == "ok") { chave = "Destaque"; g = ""; }
            icone.SetResourceReference(TextBlock.ForegroundProperty, chave);
            bola.SetResourceReference(Border.BackgroundProperty, chave == "Destaque" ? "DestaqueSuave" : chave + "Suave");
            icone.Text = g;
            titulo.Text = tit;
            texto.Text = txt;
            sim.Content = textoSim;
            sim.Style = (Style)Application.Current.Resources[tipo == "perigo" ? "BtnPerigo" : "BtnDestaque"];
            nao.Visibility = textoNao == null ? Visibility.Collapsed : Visibility.Visible;
            if (textoNao != null) nao.Content = textoNao;
            resposta = false;
            overlay.Visibility = Visibility.Visible;
            quadro = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.PushFrame(quadro);
            overlay.Visibility = Visibility.Collapsed;
            return resposta;
        }

        public static void Aviso(string tit, string txt) { Mostrar(tit, txt, "aviso"); }
    }
}
