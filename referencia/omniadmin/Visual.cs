using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace OmniAdmin
{
    // ---------------------------------------------------------------- janelas no estilo do macOS (translúcidas e arredondadas)
    public class JanelaMac
    {
        public readonly Window W;
        public readonly StackPanel Corpo;
        readonly Border raiz;

        public JanelaMac(string titulo, double largura, bool noTopo = false)
        {
            W = new Window
            {
                Title = titulo, Width = largura, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, Topmost = noTopo, WindowStartupLocation = WindowStartupLocation.CenterScreen,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 13
            };
            W.SetResourceReference(Control.ForegroundProperty, "Texto");
            var principal = Janelas.Principal;
            if (principal != null && principal.IsVisible && !noTopo) { W.Owner = principal; W.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            Color fundo = Ui.Cor(Tema.Atual.Fundo);
            bool win11 = App.EhWindows11;
            raiz = new Border { CornerRadius = new CornerRadius(win11 ? 0 : 16), BorderThickness = new Thickness(win11 ? 0 : 1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)) };
            if (win11)
            {
                // Windows 11: vidro de verdade (Acrílico) + cantos arredondados do próprio Windows
                W.WindowStyle = WindowStyle.SingleBorderWindow;
                WindowChrome.SetWindowChrome(W, new WindowChrome { CaptionHeight = 38, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(-1), UseAeroCaptionButtons = false, CornerRadius = new CornerRadius(0) });
                W.Background = Brushes.Transparent;
                raiz.Background = new SolidColorBrush(Ui.ComAlfa(Ui.Misturar(fundo, Colors.Black, 0.25), 0.45));
                W.SourceInitialized += (s, e) =>
                {
                    var h = new WindowInteropHelper(W).Handle;
                    try
                    {
                        var src = HwndSource.FromHwnd(h);
                        if (src != null && src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                        Nativo.ModoEscuro(h, Ui.Luminancia(fundo) <= 0.55);
                        Nativo.CantosArredondados(h);
                        Nativo.EstenderVidro(h);
                        Nativo.SemBotoesDoSistema(h, true);
                        if (!Nativo.Efeito(h, false)) raiz.Background = new SolidColorBrush(Ui.Misturar(fundo, Colors.Black, 0.2));
                    }
                    catch { raiz.Background = new SolidColorBrush(Ui.Misturar(fundo, Colors.Black, 0.2)); }
                };
            }
            else
            {
                // Windows 10: janela sem borda com fundo semitransparente e cantos arredondados
                W.WindowStyle = WindowStyle.None;
                W.AllowsTransparency = true;
                W.Background = Brushes.Transparent;
                raiz.Background = new SolidColorBrush(Ui.ComAlfa(Ui.Misturar(fundo, Colors.Black, 0.15), 0.94));
                raiz.Margin = new Thickness(10);
                raiz.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45 };
                W.Width = largura + 20;
            }
            var sp = new StackPanel();
            // Barra de título com os três botões coloridos
            var barra = new Grid { Height = 38, Background = Brushes.Transparent };
            var luzes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var fechar = Luz("#FF5F57", "");
            fechar.MouseLeftButtonUp += (s, e) => W.Close();
            luzes.Children.Add(fechar); luzes.Children.Add(Luz("#FEBC2E", null)); luzes.Children.Add(Luz("#28C840", null));
            WindowChrome.SetIsHitTestVisibleInChrome(luzes, true);
            barra.Children.Add(luzes);
            var t = new TextBlock { Text = titulo, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, FontWeight = FontWeights.SemiBold, IsHitTestVisible = false };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextoSec");
            barra.Children.Add(t);
            if (!win11) barra.MouseLeftButtonDown += (s, e) => { try { W.DragMove(); } catch { } };
            sp.Children.Add(barra);
            Corpo = new StackPanel { Margin = new Thickness(22, 4, 22, 20) };
            sp.Children.Add(Corpo);
            raiz.Child = sp;
            W.Content = raiz;
            W.KeyDown += (s, e) => { if (e.Key == Key.Escape) W.Close(); };
        }

        static Grid Luz(string cor, string glifo)
        {
            var g = new Grid { Width = 13, Height = 13, Margin = new Thickness(0, 0, 8, 0), Cursor = glifo != null ? Cursors.Hand : Cursors.Arrow };
            g.Children.Add(new Ellipse { Fill = new SolidColorBrush(Ui.Cor(cor)), Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)), StrokeThickness = 0.5 });
            if (glifo != null)
            {
                var x = Ui.Glifo(glifo, 7, new SolidColorBrush(Color.FromArgb(0xAA, 0x4D, 0, 0)));
                x.Opacity = 0;
                g.Children.Add(x);
                g.MouseEnter += (s, e) => x.Opacity = 1;
                g.MouseLeave += (s, e) => x.Opacity = 0;
            }
            return g;
        }

        public bool? Mostrar() { return W.ShowDialog(); }

        // Ícone grande em azulejo + título + texto (cabeçalho das caixas)
        public void Cabecalho(string glifo, string cor, string titulo, string texto)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(Kit.Tile(glifo, cor, 48));
            var sp = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Kit.Texto(titulo, "Texto", 16, true));
            if (!string.IsNullOrEmpty(texto)) { var d = Kit.Texto(texto, "TextoSec", 12.5); d.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(d); }
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            Corpo.Children.Add(g);
        }

        public WrapPanel Botoes(bool direita = true)
        {
            var l = new WrapPanel { HorizontalAlignment = direita ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) };
            Corpo.Children.Add(l);
            return l;
        }

        // Caixa de pergunta/aviso (substitui a MessageBox quando a janela principal está fechada)
        public static bool Pergunta(string titulo, string texto, string tipo, string sim, string nao)
        {
            var j = new JanelaMac(titulo, 440, true);
            string glifo = tipo == "perigo" ? "" : tipo == "aviso" ? "" : tipo == "ok" ? "" : "";
            string cor = tipo == "perigo" ? "#EF4444" : tipo == "aviso" ? "#F59E0B" : tipo == "ok" ? "#22C55E" : "#3B82F6";
            j.Cabecalho(glifo, cor, titulo, null);
            var tb = Kit.Texto(texto, "Texto", 13);
            var sv = new ScrollViewer { Content = tb, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            j.Corpo.Children.Add(sv);
            bool r = false;
            var l = j.Botoes();
            if (nao != null) Kit.Botao(l, nao, null, () => j.W.Close());
            var b = Kit.Botao(l, sim, null, () => { r = true; j.W.Close(); }, tipo == "perigo" ? "BtnPerigo" : "BtnDestaque");
            b.IsDefault = true;
            j.W.Loaded += (s, e) => b.Focus();
            j.Mostrar();
            return r || nao == null;
        }
    }

    // ---------------------------------------------------------------- avatares e papéis de parede
    public static class Visual
    {
        public static event Action Mudou;
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();
        public static string PastaAvatares { get { return System.IO.Path.Combine(App.PastaDados, "avatares"); } }
        public static string PastaPapeis { get { return System.IO.Path.Combine(App.PastaDados, "papeis"); } }

        public static readonly string[][] Presets = {
            new[] { "#B6F23A", "#3F7D0B", "" }, new[] { "#38BDF8", "#1D4ED8", "" }, new[] { "#A78BFA", "#6D28D9", "" }, new[] { "#F472B6", "#BE185D", "" },
            new[] { "#FB923C", "#C2410C", "" }, new[] { "#2DD4BF", "#0F766E", "" }, new[] { "#FACC15", "#A16207", "" }, new[] { "#F87171", "#B91C1C", "" },
            new[] { "#60A5FA", "#1E3A8A", "" }, new[] { "#34D399", "#065F46", "" }, new[] { "#E5E7EB", "#4B5563", "" }, new[] { "#C084FC", "#7E22CE", "" },
            new[] { "#F9A8D4", "#9D174D", "" }, new[] { "#93C5FD", "#312E81", "" }, new[] { "#FDE68A", "#B45309", "" }, new[] { "#111827", "#000000", "" },
            new[] { "#22D3EE", "#0E7490", "" }, new[] { "#F43F5E", "#881337", "" }, new[] { "#84CC16", "#365314", "" }, new[] { "#818CF8", "#3730A3", "" },
            new[] { "#FBBF24", "#92400E", "" }, new[] { "#10B981", "#064E3B", "" }, new[] { "#E879F9", "#86198F", "" }, new[] { "#F97316", "#7C2D12", "" },
            new[] { "#0EA5E9", "#0C4A6E", "" }, new[] { "#A3E635", "#3F6212", "" }, new[] { "#FB7185", "#9F1239", "" }, new[] { "#94A3B8", "#1E293B", "" },
            new[] { "#2DD4BF", "#134E4A", "" }, new[] { "#C4B5FD", "#5B21B6", "" }, new[] { "#FCA5A5", "#991B1B", "" }, new[] { "#67E8F9", "#155E75", "" },
            new[] { "#FDBA74", "#9A3412", "" }, new[] { "#86EFAC", "#166534", "" }, new[] { "#F0ABFC", "#701A75", "" }, new[] { "#7DD3FC", "#075985", "" },
            new[] { "#FDE047", "#854D0E", "" }, new[] { "#5EEAD4", "#115E59", "" }, new[] { "#A5B4FC", "#312E81", "" }, new[] { "#1F2937", "#030712", "" } };

        // Galeria pública (DiceBear: avatares livres para uso, gerados pela internet e guardados no PC)
        public static readonly string[][] EstilosOnline = {
            new[] { "adventurer", "Aventureiros" }, new[] { "adventurer-neutral", "Aventureiros (rosto)" }, new[] { "avataaars", "Avataaars" }, new[] { "avataaars-neutral", "Avataaars (rosto)" },
            new[] { "big-ears", "Orelhudos" }, new[] { "big-ears-neutral", "Orelhudos (rosto)" }, new[] { "big-smile", "Sorrisão" }, new[] { "bottts", "Robôs" }, new[] { "bottts-neutral", "Robôs (rosto)" },
            new[] { "croodles", "Rabiscos" }, new[] { "croodles-neutral", "Rabiscos (rosto)" }, new[] { "dylan", "Dylan" }, new[] { "fun-emoji", "Emojis" }, new[] { "lorelei", "Lorelei" },
            new[] { "lorelei-neutral", "Lorelei (rosto)" }, new[] { "micah", "Micah" }, new[] { "miniavs", "Mini" }, new[] { "notionists", "Notion" }, new[] { "notionists-neutral", "Notion (rosto)" },
            new[] { "open-peeps", "Open Peeps" }, new[] { "personas", "Personas" }, new[] { "pixel-art", "Pixel art" }, new[] { "pixel-art-neutral", "Pixel art (rosto)" }, new[] { "thumbs", "Joinhas" },
            new[] { "toon-head", "Desenho" }, new[] { "glass", "Vidro" }, new[] { "rings", "Anéis" }, new[] { "shapes", "Formas" }, new[] { "identicon", "Identicon" }, new[] { "icons", "Ícones" } };
        public static readonly string[] Sementes = { "Lucas", "Aurora", "Nova", "Orion", "Luna", "Atlas", "Sol", "Maya", "Theo", "Iris", "Leo", "Zoe", "Kai", "Lia", "Ravi", "Nina", "Hugo", "Bia" };
        public const int TotalAbstratos = 24, TotalIniciais = 12;
        // Papéis de parede públicos (Lorem Picsum / Unsplash)
        public static readonly int[] PapeisOnline = { 1018, 1015, 1016, 1036, 1039, 1043, 1044, 1050, 10, 1011, 1025, 1069 };

        public static ImageSource Imagem(string spec, bool ilha = false)
        {
            if (string.IsNullOrEmpty(spec)) return Ui.Logo;
            ImageSource r;
            if (cache.TryGetValue(spec, out r)) return r;
            try
            {
                if (spec.StartsWith("preset:")) r = DesenharPreset(int.Parse(spec.Substring(7)), 256);
                else if (spec.StartsWith("abstrato:")) r = DesenharAbstrato(int.Parse(spec.Substring(9)), 256);
                else if (spec.StartsWith("iniciais:")) r = DesenharIniciais(int.Parse(spec.Substring(9)), 256);
                else if (spec.StartsWith("gradiente:")) r = DesenharGradiente(int.Parse(spec.Substring(10)), 640, 400);
                else if (File.Exists(spec)) r = Carregar(spec, 0);
            }
            catch (Exception ex) { App.Log("Imagem " + spec + ": " + ex.Message); }
            if (r == null) return spec.StartsWith("gradiente:") || spec.Contains("papeis") ? null : Ui.Logo;
            cache[spec] = r;
            return r;
        }

        public static BitmapSource Carregar(string arquivo, int largura)
        {
            var b = new BitmapImage();
            using (var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                if (largura > 0) b.DecodePixelWidth = largura;
                b.StreamSource = fs;
                b.EndInit();
            }
            b.Freeze();
            return b;
        }

        public static ImageSource AvatarApp { get { return Imagem(Tema.Atual.Avatar); } }
        public static ImageSource AvatarIlha { get { return Imagem(string.IsNullOrEmpty(Tema.Atual.AvatarIlha) ? Tema.Atual.Avatar : Tema.Atual.AvatarIlha); } }
        public static ImageSource PapelApp { get { return string.IsNullOrEmpty(Tema.Atual.PapelApp) ? null : ImagemPapel(Tema.Atual.PapelApp); } }
        public static ImageSource PapelIlha { get { return string.IsNullOrEmpty(Tema.Atual.PapelIlha) ? null : ImagemPapel(Tema.Atual.PapelIlha); } }

        // Papel de parede carregado já reduzido (foto 4K inteira deixava as animações da ilha travando)
        static ImageSource ImagemPapel(string spec)
        {
            if (!File.Exists(spec)) return Imagem(spec);
            ImageSource r;
            if (cache.TryGetValue("papel|" + spec, out r)) return r;
            try { r = Carregar(spec, 1600); cache["papel|" + spec] = r; return r; }
            catch (Exception ex) { App.Log("Papel " + spec + ": " + ex.Message); return null; }
        }

        public static void Avisar() { if (Mudou != null) Mudou(); }

        public static BitmapSource DesenharPreset(int i, int tam)
        {
            var p = Presets[Math.Max(0, Math.Min(Presets.Length - 1, i))];
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var gr = new LinearGradientBrush(Ui.Cor(p[0]), Ui.Cor(p[1]), new Point(0, 0), new Point(1, 1));
                dc.DrawRoundedRectangle(gr, null, new Rect(0, 0, tam, tam), tam * 0.26, tam * 0.26);
                var brilho = new RadialGradientBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF)) { Center = new Point(0.3, 0.2), GradientOrigin = new Point(0.3, 0.2), RadiusX = 0.8, RadiusY = 0.8 };
                dc.DrawRoundedRectangle(brilho, null, new Rect(0, 0, tam, tam), tam * 0.26, tam * 0.26);
                var ft = new FormattedText(p[2], System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface((FontFamily)Application.Current.Resources["Icones"], FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), tam * 0.46,
                    Ui.Luminancia(Ui.Cor(p[0])) > 0.8 ? new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)) : Brushes.White);
                dc.DrawText(ft, new Point((tam - ft.Width) / 2, (tam - ft.Height) / 2));
            }
            var rt = new RenderTargetBitmap(tam, tam, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv); rt.Freeze();
            return rt;
        }

        // Avatares abstratos desenhados no próprio PC (sem internet): bolhas, formas Bauhaus e carinhas, com cores fixas por número
        static readonly string[][] Paletas = {
            new[] { "#0F172A", "#38BDF8", "#F472B6", "#FACC15" }, new[] { "#1E1B4B", "#A78BFA", "#34D399", "#F97316" }, new[] { "#022C22", "#B6F23A", "#2DD4BF", "#FDE68A" },
            new[] { "#3B0764", "#E879F9", "#FDE047", "#22D3EE" }, new[] { "#7C2D12", "#FDBA74", "#FEF3C7", "#F43F5E" }, new[] { "#0C4A6E", "#7DD3FC", "#F0F9FF", "#FB7185" },
            new[] { "#111827", "#F9FAFB", "#9CA3AF", "#EF4444" }, new[] { "#FFF7ED", "#FB923C", "#1E3A8A", "#10B981" } };
        public static BitmapSource DesenharAbstrato(int i, int tam)
        {
            var rnd = new Random(7919 * (i + 1));
            var pal = Paletas[i % Paletas.Length].Select(x => Ui.Cor(x)).ToArray();
            int estilo = i / Paletas.Length % 3;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, tam, tam), tam * 0.26, tam * 0.26));
                dc.DrawRectangle(new SolidColorBrush(pal[0]), null, new Rect(0, 0, tam, tam));
                if (estilo == 0)
                {
                    // bolhas de cor desfocadas (tipo papel de parede do macOS)
                    for (int k = 1; k < 4; k++)
                    {
                        var c = pal[k];
                        double cx = rnd.NextDouble(), cy = rnd.NextDouble();
                        dc.DrawRectangle(new RadialGradientBrush(Ui.ComAlfa(c, 0.95), Ui.ComAlfa(c, 0)) { Center = new Point(cx, cy), GradientOrigin = new Point(cx, cy), RadiusX = 0.45 + rnd.NextDouble() * 0.3, RadiusY = 0.45 + rnd.NextDouble() * 0.3 }, null, new Rect(0, 0, tam, tam));
                    }
                }
                else if (estilo == 1)
                {
                    // Bauhaus: círculo, quadrado girado e faixa
                    dc.DrawEllipse(new SolidColorBrush(pal[1]), null, new Point(tam * (0.25 + rnd.NextDouble() * 0.5), tam * (0.25 + rnd.NextDouble() * 0.5)), tam * 0.32, tam * 0.32);
                    dc.PushTransform(new RotateTransform(rnd.Next(0, 90), tam / 2.0, tam / 2.0));
                    dc.DrawRectangle(new SolidColorBrush(Ui.ComAlfa(pal[2], 0.9)), null, new Rect(tam * 0.45, tam * 0.1, tam * 0.4, tam * 0.4));
                    dc.Pop();
                    dc.PushTransform(new RotateTransform(rnd.Next(-45, 45), tam / 2.0, tam / 2.0));
                    dc.DrawRectangle(new SolidColorBrush(pal[3]), null, new Rect(-tam * 0.2, tam * (0.6 + rnd.NextDouble() * 0.2), tam * 1.4, tam * 0.12));
                    dc.Pop();
                }
                else
                {
                    // carinha simples
                    dc.DrawEllipse(new SolidColorBrush(pal[1]), null, new Point(tam / 2.0, tam * 0.56), tam * 0.36, tam * 0.36);
                    var olho = new SolidColorBrush(pal[0]);
                    double oy = tam * (0.5 + rnd.NextDouble() * 0.06), dx = tam * (0.12 + rnd.NextDouble() * 0.04);
                    dc.DrawEllipse(olho, null, new Point(tam / 2.0 - dx, oy), tam * 0.04, tam * 0.05);
                    dc.DrawEllipse(olho, null, new Point(tam / 2.0 + dx, oy), tam * 0.04, tam * 0.05);
                    var boca = new StreamGeometry();
                    using (var g = boca.Open()) { g.BeginFigure(new Point(tam * 0.4, tam * 0.66), false, false); g.QuadraticBezierTo(new Point(tam / 2.0, tam * (0.72 + rnd.NextDouble() * 0.06)), new Point(tam * 0.6, tam * 0.66), true, true); }
                    dc.DrawGeometry(null, new Pen(olho, tam * 0.03) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, boca);
                    dc.DrawEllipse(new SolidColorBrush(pal[2]), null, new Point(tam * (0.2 + rnd.NextDouble() * 0.6), tam * 0.12), tam * 0.12, tam * 0.12);
                }
                var brilho = new RadialGradientBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF)) { Center = new Point(0.3, 0.2), GradientOrigin = new Point(0.3, 0.2), RadiusX = 0.8, RadiusY = 0.8 };
                dc.DrawRectangle(brilho, null, new Rect(0, 0, tam, tam));
                dc.Pop();
            }
            var rt = new RenderTargetBitmap(tam, tam, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv); rt.Freeze();
            return rt;
        }

        // Iniciais do usuário (nome do AD quando já conhecido; senão o login do Windows)
        public static string Iniciais()
        {
            var n = NomeUsuario.JaSabido;
            if (string.IsNullOrWhiteSpace(n)) n = Environment.UserName ?? "";
            var partes = n.Split(new[] { ' ', '.', '_', '-' }, StringSplitOptions.RemoveEmptyEntries).Where(x => char.IsLetter(x[0])).ToArray();
            if (partes.Length >= 2) return (partes[0].Substring(0, 1) + partes[partes.Length - 1].Substring(0, 1)).ToUpperInvariant();
            if (partes.Length == 1) return partes[0].Substring(0, Math.Min(2, partes[0].Length)).ToUpperInvariant();
            return "OA";
        }
        public static BitmapSource DesenharIniciais(int i, int tam)
        {
            var ini = Iniciais();
            var p = Presets[(i * 3 + 1) % Presets.Length];
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                Brush fundo = i % 2 == 0 ? (Brush)new LinearGradientBrush(Ui.Cor(p[0]), Ui.Cor(p[1]), new Point(0, 0), new Point(1, 1)) : new SolidColorBrush(Ui.Cor(p[1]));
                if (i % 3 == 2) dc.DrawEllipse(fundo, null, new Point(tam / 2.0, tam / 2.0), tam / 2.0, tam / 2.0);
                else dc.DrawRoundedRectangle(fundo, null, new Rect(0, 0, tam, tam), tam * 0.26, tam * 0.26);
                var ft = new FormattedText(ini, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), tam * (ini.Length > 1 ? 0.4 : 0.5), Brushes.White);
                dc.DrawText(ft, new Point((tam - ft.Width) / 2, (tam - ft.Height) / 2));
            }
            var rt = new RenderTargetBitmap(tam, tam, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv); rt.Freeze();
            return rt;
        }

        static readonly string[][] Gradientes = {
            new[] { "#0F2027", "#203A43", "#2C5364" }, new[] { "#1A2980", "#26D0CE", "#1A2980" }, new[] { "#42275A", "#734B6D", "#F08A5D" },
            new[] { "#0B132B", "#3A506B", "#5BC0BE" }, new[] { "#232526", "#414345", "#B6F23A" }, new[] { "#FF5F6D", "#FFC371", "#6A3093" },
            new[] { "#134E5E", "#71B280", "#0B3D2E" }, new[] { "#000000", "#1F1C2C", "#928DAB" } };
        public static int TotalGradientes { get { return Gradientes.Length; } }

        // Papel de parede abstrato no estilo do macOS (manchas de cor desfocadas)
        public static BitmapSource DesenharGradiente(int i, int l, int a)
        {
            var g = Gradientes[Math.Max(0, Math.Min(Gradientes.Length - 1, i))];
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Ui.Cor(g[0]), Ui.Cor(g[1]), 35), null, new Rect(0, 0, l, a));
                var c3 = Ui.Cor(g[2]);
                var m1 = new RadialGradientBrush(Ui.ComAlfa(c3, 0.85), Ui.ComAlfa(c3, 0)) { Center = new Point(0.78, 0.25), GradientOrigin = new Point(0.78, 0.25), RadiusX = 0.55, RadiusY = 0.75 };
                dc.DrawRectangle(m1, null, new Rect(0, 0, l, a));
                var c1 = Ui.Misturar(Ui.Cor(g[1]), Colors.White, 0.25);
                var m2 = new RadialGradientBrush(Ui.ComAlfa(c1, 0.6), Ui.ComAlfa(c1, 0)) { Center = new Point(0.15, 0.85), GradientOrigin = new Point(0.15, 0.85), RadiusX = 0.6, RadiusY = 0.7 };
                dc.DrawRectangle(m2, null, new Rect(0, 0, l, a));
            }
            var rt = new RenderTargetBitmap(l, a, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv); rt.Freeze();
            return rt;
        }

        // Baixa (uma vez) uma imagem da internet para a pasta do OmniAdmin
        public static string Baixar(string url, string arquivo)
        {
            if (File.Exists(arquivo) && new FileInfo(arquivo).Length > 0) return arquivo;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(arquivo));
            Rede2.Preparar();
            using (var wc = new WebClient())
            {
                wc.Proxy = WebRequest.GetSystemWebProxy();
                wc.Proxy.Credentials = CredentialCache.DefaultCredentials;
                wc.Headers[HttpRequestHeader.UserAgent] = "OmniAdmin/" + App.Versao;
                var tmp = arquivo + ".tmp";
                wc.DownloadFile(url, tmp);
                if (File.Exists(arquivo)) File.Delete(arquivo);
                File.Move(tmp, arquivo);
            }
            return arquivo;
        }

        // Copia a imagem escolhida pelo usuário para a pasta do programa (assim não some se o original for apagado)
        public static string Importar(string origem, string pasta)
        {
            Directory.CreateDirectory(pasta);
            var dest = System.IO.Path.Combine(pasta, "meu_" + DateTime.Now.ToString("yyyyMMddHHmmss") + System.IO.Path.GetExtension(origem).ToLowerInvariant());
            File.Copy(origem, dest, true);
            return dest;
        }

        static Border Miniatura(ImageSource img, double tam, bool selecionado, Action clique, string dica, bool redondo = true)
        {
            var b = new Border { Width = tam, Height = tam, CornerRadius = new CornerRadius(redondo ? tam * 0.26 : 10), Margin = new Thickness(0, 0, 10, 10), Cursor = Cursors.Hand, ToolTip = dica, BorderThickness = new Thickness(2), ClipToBounds = true };
            b.SetResourceReference(Border.BorderBrushProperty, selecionado ? "Destaque" : "Borda");
            b.SetResourceReference(Border.BackgroundProperty, "Campo");
            if (img != null) b.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
            b.MouseLeftButtonUp += (s, e) => clique();
            b.MouseEnter += (s, e) => b.Opacity = 0.85;
            b.MouseLeave += (s, e) => b.Opacity = 1;
            return b;
        }

        // ---- escolher avatar (alvo: "app" ou "ilha")
        public static void EscolherAvatar(string alvo)
        {
            var j = new JanelaMac(alvo == "ilha" ? "Avatar da ilha" : "Avatar do aplicativo", 700, !Janelas.PrincipalVisivel);
            j.Cabecalho("", "#8B5CF6", alvo == "ilha" ? "Avatar da ilha dinâmica" : "Avatar do OmniAdmin", "Desenhos prontos (funcionam sem internet), a galeria pública com 30 estilos, ou uma imagem sua.");
            Func<string> atual = () => alvo == "ilha" ? Tema.Atual.AvatarIlha : Tema.Atual.Avatar;
            Action<string> definir = v =>
            {
                if (alvo == "ilha") Tema.Atual.AvatarIlha = v; else Tema.Atual.Avatar = v;
                Tema.SalvarDepois(); Avisar(); j.W.Close();
            };
            var corpo = new StackPanel();
            var rolagem = new ScrollViewer { Content = corpo, MaxHeight = 470, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) };
            j.Corpo.Children.Add(rolagem);
            Func<string, WrapPanel> secao = titulo =>
            {
                corpo.Children.Add(new TextBlock { Text = titulo, Style = Kit.S("Secao"), Margin = new Thickness(0, corpo.Children.Count == 0 ? 0 : 6, 0, 8) });
                var w = new WrapPanel(); corpo.Children.Add(w); return w;
            };
            const double T = 50;
            var wp = secao("ÍCONES");
            wp.Children.Add(Miniatura(Ui.Logo, T, atual() == "", () => definir(""), alvo == "ilha" ? "Igual ao do aplicativo" : "Logo do OmniAdmin"));
            for (int i = 0; i < Presets.Length; i++) { int k = i; wp.Children.Add(Miniatura(Imagem("preset:" + k), T, atual() == "preset:" + k, () => definir("preset:" + k), null)); }
            var wa = secao("ABSTRATOS E CARINHAS");
            for (int i = 0; i < TotalAbstratos; i++) { int k = i; wa.Children.Add(Miniatura(Imagem("abstrato:" + k), T, atual() == "abstrato:" + k, () => definir("abstrato:" + k), null)); }
            var wi = secao("SUAS INICIAIS (" + Iniciais() + ")");
            for (int i = 0; i < TotalIniciais; i++) { int k = i; wi.Children.Add(Miniatura(Imagem("iniciais:" + k), T, atual() == "iniciais:" + k, () => definir("iniciais:" + k), null)); }

            // ---- galeria pública (DiceBear)
            corpo.Children.Add(new TextBlock { Text = "GALERIA PÚBLICA (DICEBEAR · USO LIVRE)", Style = Kit.S("Secao"), Margin = new Thickness(0, 6, 0, 8) });
            var filtros = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            corpo.Children.Add(filtros);
            var lbl = Kit.Texto("", "TextoSec", 12); lbl.Margin = new Thickness(0, 0, 0, 6);
            corpo.Children.Add(lbl);
            var wo = new WrapPanel();
            corpo.Children.Add(wo);
            var disp = j.W.Dispatcher;
            int geracao = 0;
            string estiloAtual = "";
            var rnd = new Random();
            Action<string, string[]> carregar = (estilo, sementes) =>
            {
                int minha = ++geracao;
                wo.Children.Clear();
                var itens = estilo == "" ? EstilosOnline.Select((e, n) => new[] { e[0], Sementes[n % Sementes.Length] }).ToList()
                                         : sementes.Select(x => new[] { estilo, x }).ToList();
                int ok = 0, fal = 0;
                lbl.Text = "Carregando avatares da internet...";
                foreach (var it in itens)
                {
                    var est = it[0]; var semente = it[1];
                    // variações sorteadas ficam na pasta temporária; só vão para a pasta do OmniAdmin se forem escolhidas
                    var arq = System.IO.Path.Combine(semente.StartsWith("x") ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "OmniAdminAvatares") : PastaAvatares, est + "_" + semente + ".png");
                    var slot = new Border { Width = T, Height = T, Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(13) };
                    slot.SetResourceReference(Border.BackgroundProperty, "Campo");
                    wo.Children.Add(slot);
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string caminho = null;
                        try { caminho = Baixar("https://api.dicebear.com/9.x/" + est + "/png?size=256&seed=" + Uri.EscapeDataString(semente), arq); } catch { }
                        disp.BeginInvoke(new Action(() =>
                        {
                            if (minha != geracao) return;
                            if (caminho == null) { fal++; wo.Children.Remove(slot); }
                            else
                            {
                                ok++;
                                try
                                {
                                    var nomeEst = EstilosOnline.First(e => e[0] == est)[1];
                                    var m = Miniatura(Carregar(caminho, 100), T, atual() == caminho, () => definir(Fixar(caminho)), nomeEst + " · " + semente);
                                    int idx = wo.Children.IndexOf(slot);
                                    if (idx >= 0) { wo.Children.RemoveAt(idx); wo.Children.Insert(idx, m); }
                                }
                                catch { wo.Children.Remove(slot); }
                            }
                            lbl.Text = ok + fal < itens.Count ? "Carregando avatares... " + ok + "/" + itens.Count
                                : ok == 0 ? "Sem acesso à internet (ou a api.dicebear.com está bloqueada na rede). Use os desenhos acima ou uma imagem sua."
                                : estilo == "" ? "Um exemplo de cada estilo. Clique num estilo acima para ver mais dele."
                                : "Clique em \"Gerar outros\" para ver novas variações deste estilo.";
                        }));
                    });
                }
            };
            var chips = new List<Button>();
            Action<string> marcar = id => { foreach (var c in chips) c.Style = Kit.S((string)c.Tag == id ? "BtnDestaque" : "Btn"); };
            Action<string, string> chip = (id, nome) =>
            {
                var bt = new Button { Style = Kit.S("Btn"), Content = nome, Height = 28, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 6, 6), FontSize = 11.5, Tag = id };
                bt.Click += (s, e) => { estiloAtual = id; marcar(id); carregar(id, Sementes); };
                chips.Add(bt); filtros.Children.Add(bt);
            };
            chip("", "Todos");
            foreach (var e in EstilosOnline) chip(e[0], e[1]);
            marcar("");
            carregar("", null);

            var l = j.Botoes(false);
            Kit.Botao(l, "Usar uma imagem minha...", "", () =>
            {
                var f = Kit.EscolherArquivo("Escolha uma imagem", "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico|Todos os arquivos|*.*");
                if (f == null) return;
                try { definir(Importar(f, PastaAvatares)); } catch (Exception ex) { Dialogo.Aviso("Avatar", ex.Message); }
            }, "BtnDestaque");
            Kit.Botao(l, "Gerar outros", "", () =>
            {
                // sem estilo escolhido: sorteia um estilo; com estilo: novas variações dele
                if (estiloAtual == "") { estiloAtual = EstilosOnline[rnd.Next(EstilosOnline.Length)][0]; marcar(estiloAtual); }
                carregar(estiloAtual, Enumerable.Range(0, Sementes.Length).Select(n => "x" + rnd.Next(100000, 999999)).ToArray());
            });
            Kit.Botao(l, "Cancelar", null, () => j.W.Close());
            j.Mostrar();
        }

        static string Fixar(string caminho)
        {
            if (caminho.StartsWith(PastaAvatares, StringComparison.OrdinalIgnoreCase)) return caminho;
            try { Directory.CreateDirectory(PastaAvatares); var d = System.IO.Path.Combine(PastaAvatares, System.IO.Path.GetFileName(caminho)); File.Copy(caminho, d, true); return d; } catch { return caminho; }
        }

        // ---- escolher papel de parede (alvo: "app" ou "ilha")
        public static void EscolherPapel(string alvo)
        {
            var j = new JanelaMac(alvo == "ilha" ? "Papel de parede da ilha" : "Papel de parede do aplicativo", 660, !Janelas.PrincipalVisivel);
            j.Cabecalho("", "#EC4899", alvo == "ilha" ? "Fundo da ilha dinâmica" : "Fundo do OmniAdmin", "A imagem fica atrás de tudo, com a cor do tema por cima para o texto continuar legível.");
            Func<string> atual = () => alvo == "ilha" ? Tema.Atual.PapelIlha : Tema.Atual.PapelApp;
            Action<string> definir = v =>
            {
                if (alvo == "ilha") Tema.Atual.PapelIlha = v; else Tema.Atual.PapelApp = v;
                Tema.SalvarDepois(); Avisar();
            };
            j.Corpo.Children.Add(new TextBlock { Text = "ABSTRATOS", Style = Kit.S("Secao") });
            var wp = new WrapPanel();
            var semNada = new Border { Width = 112, Height = 70, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 10, 10), Cursor = Cursors.Hand, BorderThickness = new Thickness(2) };
            semNada.SetResourceReference(Border.BackgroundProperty, "Campo");
            semNada.SetResourceReference(Border.BorderBrushProperty, atual() == "" ? "Destaque" : "Borda");
            semNada.Child = new TextBlock { Text = "Sem imagem", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            semNada.MouseLeftButtonUp += (s, e) => { definir(""); j.W.Close(); };
            wp.Children.Add(semNada);
            for (int i = 0; i < TotalGradientes; i++)
            {
                int k = i;
                var m = Miniatura(Imagem("gradiente:" + k), 70, atual() == "gradiente:" + k, () => { definir("gradiente:" + k); j.W.Close(); }, null, false);
                m.Width = 112;
                wp.Children.Add(m);
            }
            j.Corpo.Children.Add(wp);
            j.Corpo.Children.Add(new TextBlock { Text = "FOTOS PÚBLICAS (UNSPLASH / PICSUM)", Style = Kit.S("Secao"), Margin = new Thickness(0, 8, 0, 8) });
            var lbl = Kit.Texto("Carregando fotos da internet...", "TextoSec", 12);
            j.Corpo.Children.Add(lbl);
            var wo = new WrapPanel();
            j.Corpo.Children.Add(new ScrollViewer { Content = wo, MaxHeight = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var disp = j.W.Dispatcher;
            int ok = 0, fal = 0;
            foreach (var id in PapeisOnline)
            {
                int idl = id;
                var mini = System.IO.Path.Combine(PastaPapeis, "picsum_" + idl + "_mini.jpg");
                var slot = new Border { Width = 112, Height = 70, Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(10) };
                slot.SetResourceReference(Border.BackgroundProperty, "Campo");
                wo.Children.Add(slot);
                new Thread(() =>
                {
                    string c = null;
                    try { c = Baixar("https://picsum.photos/id/" + idl + "/320/200", mini); } catch { }
                    disp.BeginInvoke(new Action(() =>
                    {
                        if (c == null) { fal++; wo.Children.Remove(slot); }
                        else
                        {
                            ok++;
                            var m = Miniatura(Carregar(c, 224), 70, atual() != null && atual().Contains("picsum_" + idl + "."), () =>
                            {
                                lbl.Text = "Baixando a foto em alta resolução...";
                                new Thread(() =>
                                {
                                    string g = null; string erro = null;
                                    try { g = Baixar("https://picsum.photos/id/" + idl + "/1920/1080", System.IO.Path.Combine(PastaPapeis, "picsum_" + idl + ".jpg")); } catch (Exception ex) { erro = ex.Message; }
                                    disp.BeginInvoke(new Action(() => { if (g != null) { definir(g); j.W.Close(); } else lbl.Text = "Não deu para baixar: " + erro; }));
                                }) { IsBackground = true }.Start();
                            }, "Foto " + idl, false);
                            m.Width = 112;
                            int idx = wo.Children.IndexOf(slot);
                            if (idx >= 0) { wo.Children.RemoveAt(idx); wo.Children.Insert(idx, m); }
                        }
                        lbl.Text = ok + fal < PapeisOnline.Length ? "Carregando fotos... " + ok + "/" + PapeisOnline.Length
                            : (ok == 0 ? "Sem acesso à internet (ou picsum.photos está bloqueado). Use os abstratos ou uma imagem sua." : "Fotos de picsum.photos (Unsplash, uso livre).");
                    }));
                }) { IsBackground = true }.Start();
            }
            j.Corpo.Children.Add(new TextBlock { Text = "COR DO TEMA POR CIMA DA IMAGEM", Style = Kit.S("Secao"), Margin = new Thickness(0, 8, 0, 4) });
            var sl = new Slider { Style = Kit.S("Deslizador"), Minimum = 0, Maximum = 90, Value = Tema.Atual.PapelOpacidade };
            sl.ValueChanged += (s, e) => { Tema.Atual.PapelOpacidade = (int)sl.Value; Tema.SalvarDepois(); Avisar(); };
            j.Corpo.Children.Add(sl);
            var l = j.Botoes(false);
            Kit.Botao(l, "Usar uma imagem minha...", "", () =>
            {
                var f = Kit.EscolherArquivo("Escolha uma imagem", "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos os arquivos|*.*");
                if (f == null) return;
                try { definir(Importar(f, PastaPapeis)); j.W.Close(); } catch (Exception ex) { Dialogo.Aviso("Papel de parede", ex.Message); }
            }, "BtnDestaque");
            Kit.Botao(l, "Fechar", null, () => j.W.Close());
            j.Mostrar();
        }

        // Aplica o papel de parede atrás do conteúdo de um Grid (cria as camadas na primeira vez)
        static void Recortar(Grid camada)
        {
            double l = camada.ActualWidth, a = camada.ActualHeight;
            if (l <= 0 || a <= 0) return;
            var cr = new CornerRadius(0);
            DependencyObject p = VisualTreeHelper.GetParent(camada) ?? camada.Parent;
            for (int i = 0; i < 3 && p != null; i++)
            {
                var b = p as Border;
                if (b != null) { cr = b.CornerRadius; break; }
                p = VisualTreeHelper.GetParent(p) ?? LogicalTreeHelper.GetParent(p);
            }
            if (cr.TopLeft == 0 && cr.TopRight == 0 && cr.BottomLeft == 0 && cr.BottomRight == 0) { camada.Clip = null; return; }
            Func<double, double> lim = r => Math.Max(0, Math.Min(r, Math.Min(l, a) / 2));
            double tl = lim(cr.TopLeft), tr = lim(cr.TopRight), br = lim(cr.BottomRight), bl = lim(cr.BottomLeft);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(tl, 0), true, true);
                c.LineTo(new Point(l - tr, 0), false, false);
                if (tr > 0) c.ArcTo(new Point(l, tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(l, a - br), false, false);
                if (br > 0) c.ArcTo(new Point(l - br, a), new Size(br, br), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(bl, a), false, false);
                if (bl > 0) c.ArcTo(new Point(0, a - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(0, tl), false, false);
                if (tl > 0) c.ArcTo(new Point(tl, 0), new Size(tl, tl), 0, false, SweepDirection.Clockwise, false, false);
            }
            g.Freeze();
            camada.Clip = g;
        }

        public static void AplicarPapel(Grid g, ImageSource img, int colunas, Brush sobre)
        {
            var camada = g.Children.OfType<Grid>().FirstOrDefault(x => (x.Tag as string) == "papel");
            if (img == null) { if (camada != null) camada.Visibility = Visibility.Collapsed; return; }
            if (camada == null)
            {
                camada = new Grid { Tag = "papel", IsHitTestVisible = false };
                Panel.SetZIndex(camada, -100);
                if (colunas > 1) Grid.SetColumnSpan(camada, colunas);
                if (g.RowDefinitions.Count > 1) Grid.SetRowSpan(camada, g.RowDefinitions.Count);
                camada.Children.Add(new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                camada.Children.Add(new Rectangle());
                camada.ClipToBounds = true;
                // a imagem não pode passar das bordas arredondadas do contêiner (ilha / janela)
                var cam = camada;
                SizeChangedEventHandler recortar = (s, e) => Recortar(cam);
                camada.SizeChanged += recortar;
                g.Children.Insert(0, camada);
            }
            Recortar(camada);
            camada.Visibility = Visibility.Visible;
            ((Image)camada.Children[0]).Source = img;
            var r = (Rectangle)camada.Children[1];
            r.Fill = sobre;
            r.Opacity = Tema.Atual.PapelOpacidade / 100.0;
        }
    }

    // TLS 1.2 e proxy da rede para os acessos à internet
    public static class Rede2
    {
        static bool pronto;
        public static void Preparar()
        {
            if (pronto) return;
            pronto = true;
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)768; } catch { }
        }
    }
}
