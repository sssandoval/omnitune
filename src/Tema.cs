using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace OmniTune
{
    public class DadosTema
    {
        public string Destaque = "#8B7CFF";
        public string Texto = "#E8EAF2";
        public string TextoSec = "#9097AD";
        public string Fundo = "#0E1016";
        public string Modo = "vidro";       // vidro | solido
        public string Efeito = "acrilico";  // acrilico | mica
        public int Opacidade = 85;          // 0-100: quanto da cor do fundo fica sobre o vidro
        // Tema pronto em uso e troca automática claro/escuro ("" = desligada | "horario" | "windows")
        public string TemaPronto = "OmniTune";
        public string AutoTema = "";
        public string TemaClaro = "macOS claro", TemaEscuro = "macOS escuro";
        public string HoraClaro = "07:00", HoraEscuro = "18:30";
    }

    // ---------------------------------------------------------------- temas prontos
    public class TemaPronto
    {
        public string Nome, Desc, Destaque, Texto, TextoSec, Fundo, Modo, Efeito; public int Opacidade; public bool Claro;
        public TemaPronto(string n, string d, string dest, string tx, string sec, string fundo, string modo, string efeito, int op, bool claro)
        { Nome = n; Desc = d; Destaque = dest; Texto = tx; TextoSec = sec; Fundo = fundo; Modo = modo; Efeito = efeito; Opacidade = op; Claro = claro; }
    }

    public static class Tema
    {
        public static DadosTema Atual = new DadosTema();

        public static readonly TemaPronto[] Prontos = {
            new TemaPronto("OmniTune", "O visual do OmniTune: roxo no escuro", "#8B7CFF", "#E8EAF2", "#9097AD", "#0E1016", "vidro", "acrilico", 85, false),
            new TemaPronto("OmniAdmin", "Verde-limão no escuro, igual ao programa irmão", "#B6F23A", "#F2F3F5", "#9A9CA5", "#0E0F13", "vidro", "acrilico", 72, false),
            new TemaPronto("macOS escuro", "Azul da Apple, cinza grafite e vidro", "#0A84FF", "#F5F5F7", "#98989D", "#1C1C1E", "vidro", "acrilico", 70, false),
            new TemaPronto("macOS claro", "Branco gelo, azul da Apple e vidro", "#007AFF", "#1D1D1F", "#6E6E73", "#F5F5F7", "vidro", "acrilico", 80, true),
            new TemaPronto("Windows 11 escuro", "Mica escura com azul do Windows", "#4CC2FF", "#FFFFFF", "#C5C5C5", "#202020", "vidro", "mica", 62, false),
            new TemaPronto("Windows 11 claro", "Mica clara com azul do Windows", "#005FB8", "#1A1A1A", "#5D5D5D", "#F3F3F3", "vidro", "mica", 72, true),
            new TemaPronto("Alto contraste", "Preto e branco puros, amarelo de destaque", "#FFFF00", "#FFFFFF", "#E6E6E6", "#000000", "solido", "acrilico", 100, false),
            new TemaPronto("Alto contraste claro", "Branco puro, preto e azul forte", "#0033CC", "#000000", "#1F1F1F", "#FFFFFF", "solido", "acrilico", 100, true),
            new TemaPronto("Oceano", "Verde-água sobre azul profundo", "#2DD4BF", "#E6FFFB", "#8FB8B3", "#0B1F24", "vidro", "acrilico", 74, false),
            new TemaPronto("Noite roxa", "Lilás suave no roxo escuro", "#A78BFA", "#EDE9FE", "#A39BC2", "#17122B", "vidro", "acrilico", 74, false),
            new TemaPronto("Menta", "Verde e branco, claro e calmo", "#0F9D74", "#0F1F1A", "#4F6B62", "#F2F7F5", "solido", "acrilico", 100, true) };

        public static TemaPronto AcharPronto(string nome) { return Prontos.FirstOrDefault(p => string.Equals(p.Nome, nome, StringComparison.OrdinalIgnoreCase)); }

        public static void AplicarPronto(TemaPronto p, bool manual)
        {
            if (p == null) return;
            Atual.Destaque = p.Destaque; Atual.Texto = p.Texto; Atual.TextoSec = p.TextoSec; Atual.Fundo = p.Fundo;
            Atual.Modo = p.Modo; Atual.Efeito = p.Efeito == "mica" && !App.EhWindows11 ? "acrilico" : p.Efeito; Atual.Opacidade = p.Opacidade;
            Atual.TemaPronto = p.Nome;
            if (manual && Atual.AutoTema != "")
            {
                // escolher um tema claro/escuro à mão vira o tema daquele período na troca automática
                if (p.Claro) Atual.TemaClaro = p.Nome; else Atual.TemaEscuro = p.Nome;
            }
            Aplicar(); SalvarDepois();
        }

        // ---- troca automática
        static DispatcherTimer timerAuto;
        public static void IniciarAuto()
        {
            if (timerAuto == null)
            {
                timerAuto = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
                timerAuto.Tick += (s, e) => VerificarAuto(false);
                timerAuto.Start();
            }
            VerificarAuto(false);
        }

        public static bool DeveSerClaro()
        {
            if (Atual.AutoTema == "windows")
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    { var v = k == null ? null : k.GetValue("AppsUseLightTheme"); return v != null && Convert.ToInt32(v) == 1; }
                }
                catch { return false; }
            }
            TimeSpan c, e2;
            if (!TimeSpan.TryParse(Atual.HoraClaro, out c)) c = new TimeSpan(7, 0, 0);
            if (!TimeSpan.TryParse(Atual.HoraEscuro, out e2)) e2 = new TimeSpan(18, 30, 0);
            var agora = DateTime.Now.TimeOfDay;
            return c <= e2 ? (agora >= c && agora < e2) : !(agora >= e2 && agora < c);
        }

        static bool? ultimoClaro;
        // Só troca quando o período muda (claro <-> escuro); mexer nas cores à mão no meio do período não é desfeito
        public static void VerificarAuto(bool forcar = false)
        {
            if (string.IsNullOrEmpty(Atual.AutoTema)) { ultimoClaro = null; return; }
            bool claro = DeveSerClaro();
            if (!forcar && ultimoClaro == claro) return;
            ultimoClaro = claro;
            var alvo = AcharPronto(claro ? Atual.TemaClaro : Atual.TemaEscuro);
            if (alvo == null) return;
            if (!forcar && Atual.TemaPronto == alvo.Nome) return;
            AplicarPronto(alvo, false);
        }
        public static event Action Mudou;
        static string Arquivo { get { return Path.Combine(App.PastaDados, "tema.json"); } }
        static readonly List<Window> janelasVidro = new List<Window>();
        static DispatcherTimer timerSalvar;

        public static void Carregar()
        {
            var t = Json.Ler<DadosTema>(Arquivo);
            if (t != null) Atual = t;
            Atual.Opacidade = Math.Max(0, Math.Min(100, Atual.Opacidade));
        }

        public static void Restaurar() { Atual = new DadosTema(); Aplicar(); SalvarDepois(); }

        public static void SalvarDepois()
        {
            if (timerSalvar == null)
            {
                timerSalvar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                timerSalvar.Tick += (s, e) => { timerSalvar.Stop(); Json.Gravar(Arquivo, Atual); };
            }
            timerSalvar.Stop();
            timerSalvar.Start();
        }

        // O vidro só existe de verdade se o Windows aceitou o efeito na janela principal
        public static bool VidroAtivo { get; private set; }
        public static bool VidroFalhou { get; private set; }

        public static void RegistrarJanela(Window w)
        {
            if (!janelasVidro.Contains(w)) janelasVidro.Add(w);
            AplicarFundo(w);
        }

        

        public static void Aplicar()
        {
            var r = Application.Current.Resources;
            Color fundo = Ui.Cor(Atual.Fundo), texto = Ui.Cor(Atual.Texto), sec = Ui.Cor(Atual.TextoSec), dest = Ui.Cor(Atual.Destaque);
            bool claro = Ui.Luminancia(fundo) > 0.55;
            Color rumo = claro ? Colors.Black : Colors.White;

            bool querVidro = Atual.Modo == "vidro";
            foreach (var w in janelasVidro.ToArray()) AplicarFundo(w);
            bool vidro = querVidro && VidroAtivo;

            double op = Atual.Opacidade / 100.0;
            // Tema claro com muita transparência fica cinza e sujo sobre janelas escuras: garante um mínimo de cor
            double alfaFundo = vidro ? (claro ? 0.86 + op * 0.1 : op) : 1.0;
            double alfaCard = vidro ? Math.Max(0.35, Math.Min(1.0, op * 0.6 + 0.3)) : 1.0;

            r["Fundo"] = Ui.Pincel(Ui.ComAlfa(fundo, alfaFundo));
            r["FundoSolido"] = Ui.Pincel(Ui.Misturar(fundo, rumo, 0.06));
            r["Lateral"] = Ui.Pincel(vidro ? Ui.ComAlfa(Colors.Black, claro ? 0.04 : 0.18) : Ui.Misturar(fundo, Colors.Black, claro ? 0.04 : 0.28));
            r["Card"] = Ui.Pincel(Ui.ComAlfa(Ui.Misturar(fundo, rumo, 0.05), alfaCard));
            r["CardHover"] = Ui.Pincel(Ui.ComAlfa(Ui.Misturar(fundo, rumo, 0.09), Math.Max(alfaCard, 0.6)));
            r["CardSelecionado"] = Ui.Pincel(Ui.ComAlfa(Ui.Misturar(fundo, rumo, 0.14), Math.Max(alfaCard, 0.7)));
            r["Borda"] = Ui.Pincel(Ui.ComAlfa(Ui.Misturar(fundo, rumo, 0.13), 0.9));
            r["Campo"] = Ui.Pincel(Ui.ComAlfa(Ui.Misturar(fundo, claro ? Colors.White : Colors.Black, 0.3), Math.Max(alfaCard, 0.55)));
            r["Texto"] = Ui.Pincel(texto);
            r["TextoSec"] = Ui.Pincel(sec);
            r["TextoFraco"] = Ui.Pincel(Ui.Misturar(sec, fundo, 0.38));
            r["Destaque"] = Ui.Pincel(dest);
            r["DestaqueSuave"] = Ui.Pincel(Ui.ComAlfa(dest, 0.16));
            r["DestaqueBorda"] = Ui.Pincel(Ui.ComAlfa(dest, 0.45));
            r["TextoNoDestaque"] = Ui.Pincel(Ui.Luminancia(dest) > 0.55 ? Ui.Cor("#0E0F13") : Colors.White);
            Situacao(r, "Verde", claro ? "#0B8A5F" : "#3DD6A3");
            Situacao(r, "Amarelo", claro ? "#9A6200" : "#FFB547");
            Situacao(r, "Vermelho", claro ? "#C8283A" : "#FF6B7A");
            if (Mudou != null) Mudou();
        }

        // Cores de situação: mais escuras nos temas claros, para continuar dando para ler
        static void Situacao(ResourceDictionary r, string nome, string hex)
        {
            r[nome] = Ui.Pincel(hex);
            r[nome + "Suave"] = Ui.Pincel(Ui.ComAlfa(Ui.Cor(hex), 0.16));
        }

        // Aplica translúcido ou sólido em uma janela (sem AllowsTransparency)
        static void AplicarFundo(Window w)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) { w.SourceInitialized -= QuandoPronta; w.SourceInitialized += QuandoPronta; return; }
            var src = HwndSource.FromHwnd(hwnd);
            var chrome = WindowChrome.GetWindowChrome(w);
            Color fundo = Ui.Cor(Atual.Fundo);
            bool escuro = Ui.Luminancia(fundo) <= 0.55;
            Nativo.ModoEscuro(hwnd, escuro);
            Nativo.CantosArredondados(hwnd);

            bool ok = false;
            if (Atual.Modo == "vidro")
            {
                try
                {
                    w.Background = Brushes.Transparent;
                    if (src != null && src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    if (chrome != null) chrome.GlassFrameThickness = new Thickness(-1);
                    Nativo.EstenderVidro(hwnd);
                    Nativo.SemBotoesDoSistema(hwnd, true);
                    ok = Nativo.Efeito(hwnd, Atual.Efeito == "mica");
                }
                catch (Exception ex) { App.Log("Vidro: " + ex.Message); ok = false; }
                VidroFalhou = !ok;
            }
            else VidroFalhou = false;

            if (!ok)
            {
                try { Nativo.SemEfeito(hwnd); } catch { }
                if (chrome != null) chrome.GlassFrameThickness = new Thickness(0);
                Nativo.SemBotoesDoSistema(hwnd, false);
                w.Background = Ui.Pincel(fundo);
                if (src != null && src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = fundo;
            }
            VidroAtivo = ok;
        }

        static void QuandoPronta(object sender, EventArgs e)
        {
            var w = (Window)sender;
            w.SourceInitialized -= QuandoPronta;
            Aplicar();
        }
    }

    // ---------------------------------------------------------------- chamadas do Windows (DWM)
    static class Nativo
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MARGINS { public int Esq, Dir, Cima, Baixo; }

        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int valor, int tamanho);
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WCA dados);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] static extern int GetWindowLong32(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] static extern int SetWindowLong32(IntPtr h, int i, int v);

        [StructLayout(LayoutKind.Sequential)]
        struct AccentPolicy { public int Estado; public int Flags; public uint Cor; public int Animacao; }
        [StructLayout(LayoutKind.Sequential)]
        struct WCA { public int Atributo; public IntPtr Dados; public int Tamanho; }

        const int DWMWA_USE_IMMERSIVE_DARK_MODE_ANTIGO = 19, DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_SYSTEMBACKDROP_TYPE = 38, DWMWA_MICA_EFFECT = 1029;
        const int GWL_STYLE = -16, WS_SYSMENU = 0x00080000;

        static void Atributo(IntPtr h, int a, int v) { try { DwmSetWindowAttribute(h, a, ref v, 4); } catch { } }

        public static void ModoEscuro(IntPtr h, bool escuro)
        {
            int v = escuro ? 1 : 0;
            Atributo(h, App.BuildWindows >= 18985 ? DWMWA_USE_IMMERSIVE_DARK_MODE : DWMWA_USE_IMMERSIVE_DARK_MODE_ANTIGO, v);
        }

        public static void CantosArredondados(IntPtr h) { if (App.EhWindows11) Atributo(h, DWMWA_WINDOW_CORNER_PREFERENCE, 2); }

        public static void EstenderVidro(IntPtr h)
        {
            var m = new MARGINS { Esq = -1, Dir = -1, Cima = -1, Baixo = -1 };
            DwmExtendFrameIntoClientArea(h, ref m);
        }

        // Tira os botões nativos (o DWM os desenharia por cima do vidro); os nossos ficam no lugar
        public static void SemBotoesDoSistema(IntPtr h, bool tirar)
        {
            try
            {
                int s = GetWindowLong32(h, GWL_STYLE);
                int n = tirar ? (s & ~WS_SYSMENU) : (s | WS_SYSMENU);
                if (n != s) SetWindowLong32(h, GWL_STYLE, n);
            }
            catch { }
        }

        // Retorna true se o Windows aplicou o efeito
        public static bool Efeito(IntPtr h, bool mica)
        {
            int b = App.BuildWindows;
            if (b >= 22621)
            {
                int v = mica ? 2 : 3;   // 2 = Mica, 3 = Acrílico
                return DwmSetWindowAttribute(h, DWMWA_SYSTEMBACKDROP_TYPE, ref v, 4) == 0;
            }
            if (b >= 22000)
            {
                int v = 1;
                return DwmSetWindowAttribute(h, DWMWA_MICA_EFFECT, ref v, 4) == 0;
            }
            if (b >= 10240) return Accent(h, 3);   // Windows 10: desfoque por trás
            return false;
        }

        public static void SemEfeito(IntPtr h)
        {
            int b = App.BuildWindows;
            if (b >= 22621) Atributo(h, DWMWA_SYSTEMBACKDROP_TYPE, 1);
            else if (b >= 22000) Atributo(h, DWMWA_MICA_EFFECT, 0);
            if (b >= 10240 && b < 22621) Accent(h, 0);
        }

        static bool Accent(IntPtr h, int estado)
        {
            var ap = new AccentPolicy { Estado = estado, Flags = 0, Cor = 0, Animacao = 0 };
            int tam = Marshal.SizeOf(ap);
            IntPtr p = Marshal.AllocHGlobal(tam);
            try
            {
                Marshal.StructureToPtr(ap, p, false);
                var d = new WCA { Atributo = 19, Dados = p, Tamanho = tam };
                return SetWindowCompositionAttribute(h, ref d) != 0;
            }
            finally { Marshal.FreeHGlobal(p); }
        }
    }
}
