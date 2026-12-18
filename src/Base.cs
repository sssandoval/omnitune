using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("OmniTune")]
[assembly: AssemblyProduct("OmniTune")]
[assembly: AssemblyDescription("OmniTune - otimizador do Windows")]
[assembly: AssemblyCompany("Lucas Sandoval Maioli")]
[assembly: AssemblyCopyright("Lucas Sandoval Maioli")]
[assembly: AssemblyVersion(OmniTune.App.VersaoNumerica)]
[assembly: AssemblyFileVersion(OmniTune.App.VersaoNumerica)]
[assembly: AssemblyInformationalVersion(OmniTune.App.Versao)]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

namespace OmniTune
{
    public static partial class App
    {
        // Cada alteração soma no último número (1.0.1, 1.0.2...); cada release pedida sobe para 1.1, 1.2...
        // O workflow do GitHub lê esta linha para dar nome à release.
        public const string Versao = "1.0.2";
        public const string VersaoNumerica = "1.0.2.0";
        public const string Repositorio = "https://github.com/sssandoval/omnitune";

        // Modo simulação: analisa e mostra o que faria, sem apagar nem mudar nada no Windows
        public static bool Simular;

        // OMNITUNE_DADOS permite testar sem encostar na configuração de verdade
        public static readonly string PastaDados = EscolherPastaDados();
        public static readonly string PastaLogs = Path.Combine(PastaDados, "logs");
        public static string ArquivoLog { get { return Path.Combine(PastaLogs, DateTime.Now.ToString("yyyy-MM-dd") + ".log"); } }

        static readonly object travaLog = new object();

        static string EscolherPastaDados()
        {
            var teste = Environment.GetEnvironmentVariable("OMNITUNE_DADOS");
            if (!string.IsNullOrEmpty(teste)) return Path.GetFullPath(teste);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OmniTune");
        }

        public static void Log(string texto)
        {
            try
            {
                lock (travaLog)
                {
                    Directory.CreateDirectory(PastaLogs);
                    File.AppendAllText(ArquivoLog, DateTime.Now.ToString("HH:mm:ss") + (Simular ? "  [simulação]  " : "  ") + texto + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }   // falha no registro nunca pode derrubar o programa
        }

        public static bool EhAdministrador
        {
            get
            {
                try { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
                catch { return false; }
            }
        }

        static string LerVersaoWindows(string nome)
        {
            try
            {
                var v = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", nome, null);
                return v == null ? "" : v.ToString();
            }
            catch { return ""; }
        }

        // Número do build do Windows (22000+ = Windows 11)
        static int build = -1;
        public static int BuildWindows
        {
            get
            {
                if (build < 0 && !int.TryParse(LerVersaoWindows("CurrentBuildNumber"), out build)) build = 0;
                return build;
            }
        }
        public static bool EhWindows11 { get { return BuildWindows >= 22000; } }

        public static string NomeWindows
        {
            get
            {
                var n = LerVersaoWindows("ProductName");
                if (n == "") return "Windows";
                // O registro do Windows 11 continua dizendo "Windows 10"
                return EhWindows11 ? n.Replace("Windows 10", "Windows 11") : n;
            }
        }

        public static string DetalheWindows
        {
            get { return string.Format("Versão {0} (build {1}.{2})", LerVersaoWindows("DisplayVersion"), BuildWindows, LerVersaoWindows("UBR")); }
        }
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

        // Carrega um XAML embutido (ex.: "Principal.xaml")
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
    }

    // ---------------------------------------------------------------- JSON simples
    public static class Json
    {
        public static T Ler<T>(string arquivo) where T : class
        {
            try { if (File.Exists(arquivo)) return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(arquivo, Encoding.UTF8)); }
            catch (Exception ex)
            {
                App.Log("Não consegui ler " + arquivo + ": " + ex.Message);
                // Guarda uma cópia do arquivo estragado, senão a próxima gravação apagaria o que havia nele
                try { File.Copy(arquivo, arquivo + ".estragado", true); } catch { }
            }
            return null;
        }

        // Reindenta um JSON (2 espaços), para dar para ler no Bloco de Notas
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
            return sb.ToString();
        }

        // Grava num arquivo ao lado e troca no final: se faltar luz no meio, o arquivo antigo continua inteiro
        public static bool Gravar(string arquivo, object dados)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(arquivo));
                var novo = arquivo + ".novo";
                File.WriteAllText(novo, Bonito(new JavaScriptSerializer().Serialize(dados)), Encoding.UTF8);
                if (File.Exists(arquivo)) File.Replace(novo, arquivo, null);
                else File.Move(novo, arquivo);
                return true;
            }
            catch (Exception ex) { App.Log("Não consegui gravar " + arquivo + ": " + ex.Message); return false; }
        }
    }

    // ---------------------------------------------------------------- configuração
    public class DadosConfig
    {
        public string UltimaPagina = "inicio";
        public bool AbrirNaUltima = false;
        public string DiaLimpeza = "Sunday";
        public List<ProgramaJogo> JogoProgramas = new List<ProgramaJogo>();
        public bool JogoReabrir = true, JogoPausarIndexacao = false, JogoAtalho = true;
    }

    public static class Config
    {
        public static DadosConfig Atual = new DadosConfig();
        public static string Arquivo { get { return Path.Combine(App.PastaDados, "config.json"); } }
        public static void Carregar() { Atual = Json.Ler<DadosConfig>(Arquivo) ?? new DadosConfig(); }
        public static void Salvar() { Json.Gravar(Arquivo, Atual); }
    }

    // ---------------------------------------------------------------- tarefas fora da thread da interface
    public class Tarefa
    {
        volatile bool cancelada;
        Dispatcher ui;
        // Começa "no passado": o contador do Windows fica negativo depois de uns 25 dias ligado, então zero não serve
        int ultimoAviso = unchecked(Environment.TickCount - 1000);

        public string Titulo { get; private set; }
        public string Texto { get; private set; }
        public double Porcento { get; private set; }   // -1 = não dá para saber
        public bool Cancelada { get { return cancelada; } }

        // Tarefa demorada em andamento (uma por vez); a barra de baixo da janela mostra o progresso dela
        public static Tarefa Atual { get; private set; }
        public static event Action Mudou;
        static void AvisarMudanca() { if (Mudou != null) Mudou(); }

        public void Cancelar() { cancelada = true; Texto = "Cancelando..."; AvisarMudanca(); }

        // Para o trabalho agendado, que roda sem janela nenhuma
        public static Tarefa SemTela() { return new Tarefa(); }

        // Chamar de dentro do trabalho, nos pontos em que é seguro parar
        public void Conferir() { if (cancelada) throw new OperationCanceledException(); }

        // Pode ser chamado milhares de vezes: a tela só é avisada umas 20 vezes por segundo
        public void Progresso(double porcento, string texto)
        {
            if (ui == null) return;   // rodando sem janela
            int agora = Environment.TickCount;
            if (unchecked(agora - ultimoAviso) < 50 && porcento < 100) return;
            ultimoAviso = agora;
            ui.BeginInvoke(new Action(() =>
            {
                if (Atual != this || cancelada) return;
                Porcento = porcento; Texto = texto;
                AvisarMudanca();
            }));
        }

        // titulo = null: consulta rápida e silenciosa, não ocupa a barra.
        // aoFim e aoErro voltam na thread da interface. Cancelamento chega em aoErro como OperationCanceledException.
        public static Tarefa Rodar<T>(string titulo, Func<Tarefa, T> trabalho, Action<T> aoFim, Action<Exception> aoErro = null)
        {
            bool naBarra = titulo != null;
            if (naBarra && Atual != null)
            {
                Dialogo.Aviso("Aguarde", "Ainda estou terminando: " + Atual.Titulo + ".\nEspere acabar ou cancele antes de começar outra tarefa.");
                return null;
            }
            var t = new Tarefa { Titulo = titulo, Texto = titulo, Porcento = -1, ui = Dispatcher.CurrentDispatcher };
            if (naBarra) { Atual = t; App.Log("Início: " + titulo); AvisarMudanca(); }
            var fio = new Thread(() =>
            {
                T r = default(T); Exception erro = null;
                try { r = trabalho(t); }
                catch (Exception ex) { erro = ex; }
                t.ui.BeginInvoke(new Action(() =>
                {
                    if (naBarra)
                    {
                        Atual = null;
                        App.Log((erro == null ? "Fim: " : erro is OperationCanceledException ? "Cancelada: " : "Falhou: ") + titulo);
                        AvisarMudanca();
                    }
                    if (erro == null) { if (aoFim != null) aoFim(r); return; }
                    if (!(erro is OperationCanceledException)) App.Log(erro.ToString());
                    if (aoErro != null) aoErro(erro);
                    else if (naBarra && !(erro is OperationCanceledException)) Dialogo.Aviso("Não deu certo: " + titulo, erro.Message);
                }));
            });
            fio.IsBackground = true;
            fio.SetApartmentState(ApartmentState.STA);   // WMI e recursos do Explorer funcionam melhor em STA
            fio.Start();
            return t;
        }
    }

    // ---------------------------------------------------------------- diálogo próprio dentro da janela
    public static class Dialogo
    {
        static DispatcherFrame quadro;
        static bool resposta;
        static Grid overlay; static Border bola; static TextBlock icone, titulo, texto; static Button sim, nao;

        public static bool Aberto { get { return quadro != null; } }

        public static void Ligar(FrameworkElement raiz)
        {
            overlay = Ui.Achar<Grid>(raiz, "overlayDialogo");
            bola = Ui.Achar<Border>(raiz, "dlgBola");
            icone = Ui.Achar<TextBlock>(raiz, "dlgIcone");
            titulo = Ui.Achar<TextBlock>(raiz, "dlgTitulo");
            texto = Ui.Achar<TextBlock>(raiz, "dlgTexto");
            sim = Ui.Achar<Button>(raiz, "dlgSim");
            nao = Ui.Achar<Button>(raiz, "dlgNao");
            sim.Click += (s, e) => Fechar(true);
            nao.Click += (s, e) => Fechar(false);
        }

        public static void Fechar(bool r) { resposta = r; if (quadro != null) quadro.Continue = false; }

        // tipo: info | aviso | perigo | ok. Espera a resposta sem travar a interface.
        public static bool Mostrar(string tit, string txt, string tipo = "info", string textoSim = "OK", string textoNao = null)
        {
            // Sem janela, ou já com outro diálogo aberto: usa a caixa do Windows para nenhuma pergunta se perder
            if (overlay == null || !overlay.IsLoaded || quadro != null)
            {
                var r = MessageBox.Show(txt, tit, textoNao == null ? MessageBoxButton.OK : MessageBoxButton.YesNo,
                    tipo == "perigo" || tipo == "aviso" ? MessageBoxImage.Warning : MessageBoxImage.Information);
                return r == MessageBoxResult.OK || r == MessageBoxResult.Yes;
            }
            string chave = "Destaque", g = "\uE946";
            if (tipo == "aviso") { chave = "Amarelo"; g = "\uE7BA"; }
            else if (tipo == "perigo") { chave = "Vermelho"; g = "\uE7BA"; }
            else if (tipo == "ok") { chave = "Verde"; g = "\uE73E"; }
            icone.SetResourceReference(TextBlock.ForegroundProperty, chave);
            bola.SetResourceReference(Border.BackgroundProperty, chave + "Suave");
            icone.Text = g;
            titulo.Text = tit;
            texto.Text = txt;
            sim.Content = textoSim;
            sim.Style = Kit.S(tipo == "perigo" ? "BtnPerigo" : "BtnDestaque");
            nao.Visibility = textoNao == null ? Visibility.Collapsed : Visibility.Visible;
            if (textoNao != null) nao.Content = textoNao;
            resposta = false;
            overlay.Visibility = Visibility.Visible;
            overlay.UpdateLayout();
            // Em pergunta perigosa, o Enter cai no botão seguro
            (tipo == "perigo" && textoNao != null ? nao : sim).Focus();
            quadro = new DispatcherFrame();
            try { Dispatcher.PushFrame(quadro); }
            finally { quadro = null; overlay.Visibility = Visibility.Collapsed; }
            return resposta;
        }

        public static void Aviso(string tit, string txt) { Mostrar(tit, txt, "aviso"); }
    }
}
