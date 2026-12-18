using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace OmniAdmin
{
    // Peças de interface montadas por código, todas com os estilos do tema (Estilos.xaml)
    public static class Kit
    {
        public static Style S(string chave) { return (Style)Application.Current.Resources[chave]; }

        public static TextBlock Texto(string t, string cor = "Texto", double tam = 13, bool negrito = false, bool quebra = true)
        {
            var tb = new TextBlock { Text = t ?? "", FontSize = tam, TextWrapping = quebra ? TextWrapping.Wrap : TextWrapping.NoWrap };
            if (!quebra) tb.TextTrimming = TextTrimming.CharacterEllipsis;
            if (negrito) tb.FontWeight = FontWeights.SemiBold;
            tb.SetResourceReference(TextBlock.ForegroundProperty, cor);
            return tb;
        }

        public static T Add<T>(Panel pai, T el) where T : UIElement { if (pai != null) pai.Children.Add(el); return el; }

        public static Border Tile(string glifo, string cor, double tam = 46)
        {
            var c = Ui.Cor(cor);
            var b = new Border { Width = tam, Height = tam, CornerRadius = new CornerRadius(tam * 0.28) };
            b.Background = new LinearGradientBrush(c, Ui.Misturar(c, Colors.Black, 0.35), 45);
            var g = Ui.Glifo(glifo, tam * 0.43, Brushes.White);
            g.HorizontalAlignment = HorizontalAlignment.Center; g.VerticalAlignment = VerticalAlignment.Center;
            b.Child = g;
            return b;
        }

        // Cabeçalho de página: ícone colorido + título + subtítulo (+ botão voltar)
        public static FrameworkElement Cabecalho(string titulo, string sub, string glifo, string cor, Action voltar = null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
            if (voltar != null)
            {
                var bv = new Button { Style = S("BtnIcone"), Content = "", Width = 38, Height = 38, Margin = new Thickness(0, 0, 12, 0), ToolTip = "Voltar", VerticalAlignment = VerticalAlignment.Center };
                bv.FontFamily = (FontFamily)Application.Current.Resources["Icones"];
                bv.Click += (s, e) => voltar();
                sp.Children.Add(bv);
            }
            sp.Children.Add(Tile(glifo, cor));
            var t = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(new TextBlock { Text = titulo, Style = S("Titulo") });
            if (!string.IsNullOrEmpty(sub)) t.Children.Add(new TextBlock { Text = sub, Style = S("Subtitulo"), TextWrapping = TextWrapping.Wrap, MaxWidth = 760 });
            sp.Children.Add(t);
            return sp;
        }

        // Página rolável com largura máxima confortável
        public static ScrollViewer Rolagem(out StackPanel corpo, double maxLargura = 1100)
        {
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            corpo = new StackPanel { Margin = new Thickness(34, 0, 30, 28), MaxWidth = maxLargura, HorizontalAlignment = HorizontalAlignment.Left };
            sv.Content = corpo;
            return sv;
        }

        public static StackPanel Cartao(Panel pai, string secao = null, string desc = null)
        {
            var b = new Border { Style = S("Cartao"), Margin = new Thickness(0, 0, 0, 14) };
            var sp = new StackPanel();
            if (!string.IsNullOrEmpty(secao)) sp.Children.Add(new TextBlock { Text = secao.ToUpperInvariant(), Style = S("Secao") });
            if (!string.IsNullOrEmpty(desc)) { var d = Texto(desc, "TextoSec", 12); d.Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(d); }
            b.Child = sp;
            if (pai != null) pai.Children.Add(b);
            return sp;
        }

        public static TextBlock Rotulo(Panel pai, string t)
        {
            var r = Texto(t, "TextoSec", 12, true);
            r.Margin = new Thickness(2, 8, 0, 6);
            return Add(pai, r);
        }

        public static TextBox Campo(Panel pai, string rotulo, string valor = "", string dica = null, double largura = double.NaN, bool multi = false, double altura = 96)
        {
            if (rotulo != null) Rotulo(pai, rotulo);
            var g = new Grid { HorizontalAlignment = double.IsNaN(largura) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left };
            if (!double.IsNaN(largura)) g.Width = largura;
            var t = new TextBox { Text = valor ?? "" };
            if (multi)
            {
                t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.Height = altura;
                t.VerticalContentAlignment = VerticalAlignment.Top; t.Padding = new Thickness(10, 8, 10, 8);
                t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            }
            g.Children.Add(t);
            if (!string.IsNullOrEmpty(dica))
            {
                var d = Texto(dica, "TextoFraco", 12, false, false);
                d.IsHitTestVisible = false;
                d.Margin = new Thickness(12, multi ? 9 : 0, 10, 0);
                d.VerticalAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center;
                g.Children.Add(d);
                Ui.Dica(t, d);
            }
            if (pai != null) pai.Children.Add(g);
            return t;
        }

        public static PasswordBox Senha(Panel pai, string rotulo, double largura = 260)
        {
            if (rotulo != null) Rotulo(pai, rotulo);
            var p = new PasswordBox { Width = largura, HorizontalAlignment = HorizontalAlignment.Left };
            return Add(pai, p);
        }

        public static CheckBox Interruptor(Panel pai, string texto, bool valor = false, string dica = null)
        {
            var c = new CheckBox { Style = S("Interruptor"), IsChecked = valor, Margin = new Thickness(-8, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 380 };
            if (dica == null) c.Content = texto;
            else
            {
                var sp = new StackPanel();
                sp.Children.Add(Texto(texto, "Texto", 13));
                sp.Children.Add(Texto(dica, "TextoSec", 11.5));
                c.Content = sp;
            }
            return Add(pai, c);
        }

        // Escolha única em "segmentos" (substitui ComboBox). pares: {valor, texto}
        public static Func<string> Opcoes(Panel pai, string rotulo, string[][] pares, string inicial, Action<string> mudou = null)
        {
            if (rotulo != null) Rotulo(pai, rotulo);
            var borda = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left };
            borda.SetResourceReference(Border.BackgroundProperty, "Campo");
            var wp = new WrapPanel();
            borda.Child = wp;
            string grupo = "op" + Guid.NewGuid().ToString("N");
            string[] atual = { inicial ?? pares[0][0] };
            foreach (var p in pares)
            {
                var rb = new RadioButton { Style = S("Segmento"), GroupName = grupo, Content = p[1], Tag = p[0], Padding = new Thickness(12, 0, 12, 0) };
                if (p[0] == atual[0]) rb.IsChecked = true;
                rb.Checked += (s, e) => { atual[0] = (string)((RadioButton)s).Tag; if (mudou != null) mudou(atual[0]); };
                wp.Children.Add(rb);
            }
            if (pai != null) pai.Children.Add(borda);
            return () => atual[0];
        }

        public static Button Botao(Panel pai, string texto, string glifo, Action clique, string estilo = "Btn")
        {
            var b = new Button { Style = S(estilo), Height = 36, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(14, 0, 16, 0) };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            if (!string.IsNullOrEmpty(glifo))
            {
                var g = Ui.Glifo(glifo, 13, null);
                g.Margin = new Thickness(0, 0, 8, 0);
                g.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) });
                sp.Children.Add(g);
            }
            sp.Children.Add(new TextBlock { Text = texto, VerticalAlignment = VerticalAlignment.Center });
            b.Content = sp;
            b.Tag = texto;
            if (clique != null) b.Click += (s, e) => { try { clique(); } catch (Exception ex) { App.Log(ex.ToString()); Dialogo.Aviso("Algo deu errado", ex.Message); } };
            return Add(pai, b);
        }

        public static void TextoBotao(Button b, string texto)
        {
            var sp = b.Content as StackPanel;
            if (sp == null) { b.Content = texto; return; }
            var t = sp.Children.OfType<TextBlock>().LastOrDefault();
            if (t != null) t.Text = texto;
        }

        public static WrapPanel Linha(Panel pai, double topo = 10)
        {
            var w = new WrapPanel { Margin = new Thickness(0, topo, 0, 0) };
            return Add(pai, w);
        }

        public static Grid Colunas(Panel pai, params double[] larguras)
        {
            var g = new Grid();
            foreach (var l in larguras) g.ColumnDefinitions.Add(new ColumnDefinition { Width = l <= 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(l) });
            return Add(pai, g);
        }

        public static StackPanel Coluna(Grid g, int col, double margemDireita = 14)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, margemDireita, 0) };
            Grid.SetColumn(sp, col);
            g.Children.Add(sp);
            return sp;
        }

        public static ProgressBar Barra(Panel pai)
        {
            var p = new ProgressBar { Style = S("Barra"), Margin = new Thickness(0, 6, 0, 6), Visibility = Visibility.Collapsed, Maximum = 100 };
            return Add(pai, p);
        }

        // Linha "chave: valor" para fichas de informação
        public static void Par(Panel pai, string chave, string valor, string corValor = "Texto")
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(Texto(chave, "TextoSec", 12.5));
            var tb = Texto(string.IsNullOrEmpty(valor) ? "—" : valor, corValor, 13);
            tb.FontWeight = FontWeights.SemiBold;
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);
            pai.Children.Add(g);
        }

        // Lista de PCs digitada (um por linha, vírgula, espaço ou ponto e vírgula)
        public static List<string> Pcs(string texto)
        {
            return (texto ?? "").Split(new[] { '\r', '\n', ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim().TrimStart('\\')).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Campo de computadores com atalho para a lista inteira
        public static TextBox CampoPcs(Panel pai, string pcInicial, bool varios = true, string rotulo = null)
        {
            var t = Campo(pai, rotulo ?? (varios ? "Computador(es)" : "Computador"), pcInicial, varios ? "Um ou vários PCs (um por linha ou separados por vírgula)" : "Nome ou IP do PC", double.NaN, varios, 70);
            if (varios)
            {
                var l = Linha(pai, 8);
                Botao(l, "Usar a lista inteira", "", () =>
                {
                    string erro; var pcs = Config.LerPcs(out erro);
                    if (erro != null) { Dialogo.Aviso("Lista de PCs", erro); return; }
                    t.Text = string.Join(Environment.NewLine, pcs);
                });
                Botao(l, "Limpar", "", () => t.Clear());
            }
            return t;
        }

        public static string EscolherArquivo(string titulo, string filtro, string inicial = null)
        {
            var d = new System.Windows.Forms.OpenFileDialog { Title = titulo, Filter = filtro };
            try { if (!string.IsNullOrEmpty(inicial)) { d.InitialDirectory = Path.GetDirectoryName(inicial); d.FileName = Path.GetFileName(inicial); } } catch { }
            return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.FileName : null;
        }

        public static string EscolherPasta(string descricao)
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = descricao, ShowNewFolderButton = true })
                return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null;
        }

        public static TextBox CampoArquivo(Panel pai, string rotulo, string valor, string filtro, bool pasta = false)
        {
            Rotulo(pai, rotulo);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new TextBox { Text = valor ?? "" };
            g.Children.Add(t);
            var b = new Button { Style = S("Btn"), Content = "Procurar...", Height = 36, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 0, 14, 0) };
            Grid.SetColumn(b, 1);
            b.Click += (s, e) =>
            {
                var r = pasta ? EscolherPasta(rotulo) : EscolherArquivo(rotulo, filtro, t.Text);
                if (r != null) t.Text = r;
            };
            g.Children.Add(b);
            pai.Children.Add(g);
            return t;
        }

        // Caixa simples para digitar um texto (null = cancelado)
        public static string Entrada(string titulo, string texto, string valor = "")
        {
            var j = new JanelaMac(titulo, 420, Janelas.Principal == null || !Janelas.Principal.IsVisible);
            j.Corpo.Children.Add(Texto(texto, "Texto", 13));
            var t = new TextBox { Text = valor ?? "", Margin = new Thickness(0, 12, 0, 0) };
            j.Corpo.Children.Add(t);
            bool ok = false;
            var l = j.Botoes();
            Botao(l, "Cancelar", null, () => j.W.Close());
            var b = Botao(l, "OK", null, () => { ok = true; j.W.Close(); }, "BtnDestaque");
            b.IsDefault = true;
            j.W.Loaded += (s, e) => { t.Focus(); t.SelectAll(); };
            j.Mostrar();
            return ok ? t.Text : null;
        }

        public static void Avisar(string texto) { if (Janelas.Ilha != null) Janelas.Ilha.Avisar(texto, 3); }
    }

    // ---------------------------------------------------------------- registro de execução (linhas coloridas)
    public class Registro
    {
        public readonly Border Raiz;
        readonly StackPanel linhas;
        readonly ScrollViewer sv;
        readonly StringBuilder texto = new StringBuilder();
        readonly TextBlock vazio;

        public Registro(Panel pai, double altura = 230, string textoVazio = "O resultado aparece aqui.")
        {
            Raiz = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8), Height = altura, Margin = new Thickness(0, 10, 0, 0) };
            Raiz.SetResourceReference(Border.BackgroundProperty, "Campo");
            Raiz.SetResourceReference(Border.BorderBrushProperty, "Borda");
            Raiz.BorderThickness = new Thickness(1);
            var g = new Grid();
            sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            linhas = new StackPanel();
            sv.Content = linhas;
            g.Children.Add(sv);
            vazio = Kit.Texto(textoVazio, "TextoFraco", 12);
            vazio.IsHitTestVisible = false;
            g.Children.Add(vazio);
            var menu = new ContextMenu { Style = Kit.S("Menu"), ItemContainerStyle = Kit.S("ItemMenu") };
            var mi = new MenuItem { Header = "Copiar tudo", Tag = "" };
            mi.Click += (s, e) => Copiar();
            var mi2 = new MenuItem { Header = "Limpar", Tag = "" };
            mi2.Click += (s, e) => Limpar();
            menu.Items.Add(mi); menu.Items.Add(mi2);
            Raiz.ContextMenu = menu;
            Raiz.Child = g;
            if (pai != null) pai.Children.Add(Raiz);
        }

        public void Limpar() { linhas.Children.Clear(); texto.Clear(); vazio.Visibility = Visibility.Visible; }
        public string Texto { get { return texto.ToString(); } }
        public void Copiar() { if (texto.Length > 0) { Clipboard.SetText(texto.ToString()); Kit.Avisar("Resultado copiado"); } }

        // tipo: ok | erro | aviso | info | fraco | titulo
        public void Linha(string t, string tipo = "info")
        {
            vazio.Visibility = Visibility.Collapsed;
            string glifo = "", cor = "Texto";
            switch (tipo)
            {
                case "ok": glifo = ""; cor = "Destaque"; break;
                case "erro": glifo = ""; cor = "Vermelho"; break;
                case "aviso": glifo = ""; cor = "Amarelo"; break;
                case "fraco": cor = "TextoSec"; break;
                case "titulo": cor = "Texto"; break;
            }
            var sp = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            sp.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            sp.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (glifo != "")
            {
                var g = Ui.Glifo(glifo, 11, null);
                g.SetResourceReference(TextBlock.ForegroundProperty, cor);
                g.VerticalAlignment = VerticalAlignment.Top; g.Margin = new Thickness(0, 3, 0, 0);
                sp.Children.Add(g);
            }
            var tb = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
            if (tipo == "fraco") { tb.FontFamily = new FontFamily("Cascadia Mono, Consolas"); tb.FontSize = 12; }
            if (tipo == "titulo") tb.FontWeight = FontWeights.SemiBold;
            tb.SetResourceReference(TextBlock.ForegroundProperty, tipo == "ok" || tipo == "erro" || tipo == "aviso" ? "Texto" : cor);
            Grid.SetColumn(tb, glifo == "" ? 0 : 1);
            if (glifo == "") Grid.SetColumnSpan(tb, 2);
            sp.Children.Add(tb);
            linhas.Children.Add(sp);
            texto.AppendLine((tipo == "ok" ? "[OK] " : tipo == "erro" ? "[ERRO] " : tipo == "aviso" ? "[!] " : "") + t);
            if (linhas.Children.Count > 3000) linhas.Children.RemoveAt(0);
            sv.ScrollToEnd();
        }

        public void Ok(string t) { Linha(t, "ok"); }
        public void Erro(string t) { Linha(t, "erro"); }
        public void Aviso(string t) { Linha(t, "aviso"); }
        public void Info(string t) { Linha(t, "info"); }
        public void Saida(string t)
        {
            if (string.IsNullOrEmpty(t)) return;
            foreach (var l in t.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)) Linha(l, "fraco");
        }
    }

    // ---------------------------------------------------------------- tabela com filtro e ordenação
    public class Tabela
    {
        public readonly ListView Lista;
        public readonly ObservableCollection<object> Itens = new ObservableCollection<object>();
        public readonly ListCollectionView Vista;
        public readonly TextBox Filtro;
        public readonly TextBlock Contagem;
        public readonly FrameworkElement Raiz;
        public Func<object, string> TextoBusca;
        public Func<object, bool> FiltroExtra;
        readonly GridView gv = new GridView();
        readonly ContextMenu menu;
        readonly TextBlock vazio;
        string campoOrdem; bool desc;

        public Tabela(Panel pai, double altura = 420, bool comFiltro = true, string textoVazio = "Nada para mostrar ainda.")
        {
            var raiz = new StackPanel();
            var topo = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            Contagem = Kit.Texto("", "TextoSec", 12);
            Contagem.VerticalAlignment = VerticalAlignment.Center;
            topo.Children.Add(Contagem);
            if (comFiltro)
            {
                var gf = new Grid { HorizontalAlignment = HorizontalAlignment.Right, Width = 240 };
                Filtro = new TextBox { Height = 32, Padding = new Thickness(30, 0, 10, 0), FontSize = 12 };
                gf.Children.Add(Filtro);
                var lupa = Ui.Glifo("", 12, null); lupa.SetResourceReference(TextBlock.ForegroundProperty, "TextoFraco");
                lupa.Margin = new Thickness(11, 0, 0, 0); lupa.IsHitTestVisible = false; lupa.HorizontalAlignment = HorizontalAlignment.Left; lupa.VerticalAlignment = VerticalAlignment.Center;
                gf.Children.Add(lupa);
                var dica = Kit.Texto("Filtrar...", "TextoFraco", 12); dica.IsHitTestVisible = false; dica.Margin = new Thickness(31, 0, 0, 0); dica.VerticalAlignment = VerticalAlignment.Center;
                gf.Children.Add(dica);
                Ui.Dica(Filtro, dica);
                Filtro.TextChanged += (s, e) => Atualizar();
                topo.Children.Add(gf);
            }
            raiz.Children.Add(topo);

            var borda = new Border { Style = Kit.S("Cartao"), Padding = new Thickness(6, 2, 6, 6), Height = altura };
            var g = new Grid();
            Lista = new ListView { Background = Brushes.Transparent, BorderThickness = new Thickness(0), ItemContainerStyle = Kit.S("Linha"), SelectionMode = SelectionMode.Extended };
            Lista.SetResourceReference(Control.ForegroundProperty, "Texto");
            VirtualizingPanel.SetIsVirtualizing(Lista, true);
            VirtualizingPanel.SetVirtualizationMode(Lista, VirtualizationMode.Recycling);
            gv.ColumnHeaderContainerStyle = Kit.S("Cabecalho");
            Lista.View = gv;
            Vista = new ListCollectionView(Itens);
            Vista.Filter = Passa;
            Lista.ItemsSource = Vista;
            g.Children.Add(Lista);
            vazio = Kit.Texto(textoVazio, "TextoSec", 13);
            vazio.HorizontalAlignment = HorizontalAlignment.Center; vazio.VerticalAlignment = VerticalAlignment.Center; vazio.IsHitTestVisible = false;
            g.Children.Add(vazio);
            borda.Child = g;
            raiz.Children.Add(borda);

            menu = new ContextMenu { Style = Kit.S("Menu"), ItemContainerStyle = Kit.S("ItemMenu") };
            Lista.ContextMenu = menu;
            Lista.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                var h = e.OriginalSource as GridViewColumnHeader;
                if (h == null || !(h.Tag is string)) return;
                Ordenar((string)h.Tag, (string)h.Tag == campoOrdem ? !desc : false);
            }));
            Lista.KeyDown += (s, e) => { if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { Copiar(false); e.Handled = true; } };
            Itens.CollectionChanged += (s, e) => AtualizarContagem();
            Raiz = raiz;
            if (pai != null) pai.Children.Add(raiz);
            AtualizarContagem();
        }

        // tipo: texto | forte | fraco | chip (usa a propriedade Tom: ok/aviso/erro/neutro) | numero
        public Tabela Coluna(string titulo, string campo, double largura, string tipo = "texto", string campoOrdenar = null)
        {
            var col = new GridViewColumn { Width = largura };
            col.Header = new GridViewColumnHeader { Style = Kit.S("Cabecalho"), Content = titulo.ToUpperInvariant(), Tag = campoOrdenar ?? campo };
            var f = new FrameworkElementFactory(typeof(TextBlock));
            f.SetBinding(TextBlock.TextProperty, new Binding(campo));
            f.SetValue(TextBlock.MarginProperty, new Thickness(4, 0, 0, 0));
            f.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            f.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            if (tipo == "forte") f.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            if (tipo == "fraco") { f.SetResourceReference(TextBlock.ForegroundProperty, "TextoSec"); f.SetBinding(FrameworkElement.ToolTipProperty, new Binding(campo)); }
            if (tipo == "numero") f.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            FrameworkElementFactory raiz = f;
            if (tipo == "chip")
            {
                f.SetValue(TextBlock.FontSizeProperty, 11.0);
                f.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
                f.SetValue(TextBlock.MarginProperty, new Thickness(0));
                f.SetValue(FrameworkElement.StyleProperty, EstiloTom(typeof(TextBlock), TextBlock.ForegroundProperty, ""));
                raiz = new FrameworkElementFactory(typeof(Border));
                raiz.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
                raiz.SetValue(Border.PaddingProperty, new Thickness(8, 3, 8, 3));
                raiz.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
                raiz.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 0, 0, 0));
                raiz.SetValue(FrameworkElement.StyleProperty, EstiloTom(typeof(Border), Border.BackgroundProperty, "Suave"));
                raiz.AppendChild(f);
            }
            col.CellTemplate = new DataTemplate { VisualTree = raiz };
            gv.Columns.Add(col);
            return this;
        }

        static readonly Dictionary<string, Style> estilos = new Dictionary<string, Style>();
        static Style EstiloTom(Type tipo, DependencyProperty prop, string sufixo)
        {
            var k = tipo.Name + sufixo;
            Style st;
            if (estilos.TryGetValue(k, out st)) return st;
            st = new Style(tipo);
            st.Setters.Add(new Setter(prop, new DynamicResourceExtension("Cinza" + sufixo)));
            foreach (var par in new[] { new[] { "ok", "Destaque" }, new[] { "aviso", "Amarelo" }, new[] { "erro", "Vermelho" }, new[] { "info", "Azul" }, new[] { "verde", "Verde" }, new[] { "laranja", "Laranja" } })
            {
                var dt = new DataTrigger { Binding = new Binding("Tom"), Value = par[0] };
                dt.Setters.Add(new Setter(prop, new DynamicResourceExtension(par[1] + sufixo)));
                st.Triggers.Add(dt);
            }
            estilos[k] = st;
            return st;
        }

        public MenuItem Menu(string texto, string glifo, Action<object> acao)
        {
            var mi = new MenuItem { Header = texto, Tag = glifo };
            mi.Click += (s, e) =>
            {
                var o = Lista.SelectedItem;
                if (o == null) return;
                try { acao(o); } catch (Exception ex) { App.Log(ex.ToString()); Dialogo.Aviso("Algo deu errado", ex.Message); }
            };
            menu.Items.Add(mi);
            return mi;
        }
        public void MenuSeparador() { menu.Items.Add(new Separator { Margin = new Thickness(8, 4, 8, 4), Opacity = 0.3 }); }
        public void MenuCopiar()
        {
            if (menu.Items.Count > 0) MenuSeparador();
            var a = new MenuItem { Header = "Copiar linhas selecionadas", Tag = "" }; a.Click += (s, e) => Copiar(false); menu.Items.Add(a);
            var b = new MenuItem { Header = "Copiar tabela inteira", Tag = "" }; b.Click += (s, e) => Copiar(true); menu.Items.Add(b);
            var c = new MenuItem { Header = "Exportar (CSV / Excel)...", Tag = "" }; c.Click += (s, e) => Exportar(); menu.Items.Add(c);
        }

        public IEnumerable<T> Selecionados<T>() { return Lista.SelectedItems.Cast<object>().OfType<T>(); }

        bool Passa(object o)
        {
            if (FiltroExtra != null && !FiltroExtra(o)) return false;
            var t = Filtro == null ? "" : Filtro.Text.Trim();
            if (t.Length == 0) return true;
            var txt = TextoBusca != null ? TextoBusca(o) : TextoLinha(o, "  ");
            return txt.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void Atualizar() { Vista.Refresh(); AtualizarContagem(); }

        void AtualizarContagem()
        {
            int total = Itens.Count, vis = Vista.Count;
            Contagem.Text = total == 0 ? "" : (vis == total ? total + " item(ns)" : vis + " de " + total + " item(ns)");
            vazio.Visibility = vis == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        public void Definir(IEnumerable itens)
        {
            Itens.Clear();
            foreach (var i in itens) Itens.Add(i);
            AtualizarContagem();
        }

        public void TextoVazio(string t) { vazio.Text = t; }

        public void Ordenar(string campo, bool decrescente)
        {
            campoOrdem = campo; desc = decrescente;
            Vista.CustomSort = new Comparador(campo, decrescente);
        }

        class Comparador : IComparer
        {
            readonly string campo; readonly bool desc;
            public Comparador(string c, bool d) { campo = c; desc = d; }
            public int Compare(object a, object b)
            {
                var va = Valor(a, campo); var vb = Valor(b, campo);
                int r;
                if (va == null && vb == null) r = 0;
                else if (va == null) r = -1;
                else if (vb == null) r = 1;
                else if (va is IComparable && va.GetType() == vb.GetType()) r = ((IComparable)va).CompareTo(vb);
                else r = string.Compare(va.ToString(), vb.ToString(), StringComparison.CurrentCultureIgnoreCase);
                return desc ? -r : r;
            }
        }

        public static object Valor(object o, string campo)
        {
            if (o == null) return null;
            var p = o.GetType().GetProperty(campo);
            if (p != null) return p.GetValue(o, null);
            var f = o.GetType().GetField(campo);
            return f == null ? null : f.GetValue(o);
        }

        string TextoLinha(object o, string sep)
        {
            return string.Join(sep, gv.Columns.Select(c => { var b = c.CellTemplate == null ? null : CampoDa(c); var v = b == null ? null : Valor(o, b); return v == null ? "" : v.ToString(); }));
        }

        static string CampoDa(GridViewColumn c)
        {
            var h = c.Header as GridViewColumnHeader;
            return h == null ? null : h.Tag as string;
        }

        public void Copiar(bool tudo)
        {
            var linhas = tudo ? Vista.Cast<object>().ToList() : Lista.SelectedItems.Cast<object>().ToList();
            if (linhas.Count == 0) linhas = Vista.Cast<object>().ToList();
            if (linhas.Count == 0) return;
            var sb = new StringBuilder();
            sb.AppendLine(string.Join("\t", gv.Columns.Select(c => ((GridViewColumnHeader)c.Header).Content)));
            foreach (var o in linhas) sb.AppendLine(TextoLinha(o, "\t"));
            Clipboard.SetText(sb.ToString());
            Kit.Avisar(linhas.Count + " linha(s) copiada(s)");
        }

        public void Exportar(string nomeBase = "OmniAdmin")
        {
            var linhas = Vista.Cast<object>().ToList();
            if (linhas.Count == 0) { Dialogo.Aviso("Nada para exportar", "A tabela está vazia."); return; }
            var cab = gv.Columns.Select(c => Convert.ToString(((GridViewColumnHeader)c.Header).Content)).ToList();
            var dados = linhas.Select(o => gv.Columns.Select(c => { var v = Valor(o, CampoDa(c)); return v == null ? "" : v.ToString(); }).ToList()).ToList();
            Exportador.Salvar(nomeBase, cab, dados);
        }
    }

    // ---------------------------------------------------------------- exportar CSV / Excel (SpreadsheetML, abre direto no Excel)
    public static class Exportador
    {
        public static void Salvar(string nomeBase, List<string> cab, List<List<string>> linhas)
        {
            var d = new System.Windows.Forms.SaveFileDialog
            {
                Title = "Exportar resultado",
                Filter = "Excel (*.xls)|*.xls|CSV separado por ponto e vírgula (*.csv)|*.csv",
                FileName = nomeBase + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm"),
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            try
            {
                if (d.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    var sb = new StringBuilder();
                    Func<string, string> q = x => "\"" + (x ?? "").Replace("\"", "\"\"") + "\"";
                    sb.AppendLine(string.Join(";", cab.Select(q)));
                    foreach (var l in linhas) sb.AppendLine(string.Join(";", l.Select(q)));
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
                }
                else
                {
                    Func<string, string> x = s => System.Security.SecurityElement.Escape(s ?? "");
                    var sb = new StringBuilder();
                    sb.Append("<?xml version=\"1.0\"?><?mso-application progid=\"Excel.Sheet\"?>");
                    sb.Append("<Workbook xmlns=\"urn:schemas-microsoft-com:office:spreadsheet\" xmlns:ss=\"urn:schemas-microsoft-com:office:spreadsheet\">");
                    sb.Append("<Styles><Style ss:ID=\"c\"><Font ss:Bold=\"1\" ss:Color=\"#FFFFFF\"/><Interior ss:Color=\"#1F2937\" ss:Pattern=\"Solid\"/></Style></Styles>");
                    sb.Append("<Worksheet ss:Name=\"Resultado\"><Table>");
                    foreach (var c in cab) sb.Append("<Column ss:Width=\"150\"/>");
                    sb.Append("<Row>"); foreach (var c in cab) sb.Append("<Cell ss:StyleID=\"c\"><Data ss:Type=\"String\">" + x(c) + "</Data></Cell>"); sb.Append("</Row>");
                    foreach (var l in linhas) { sb.Append("<Row>"); foreach (var c in l) sb.Append("<Cell><Data ss:Type=\"String\">" + x(c) + "</Data></Cell>"); sb.Append("</Row>"); }
                    sb.Append("</Table><WorksheetOptions xmlns=\"urn:schemas-microsoft-com:office:excel\"><FreezePanes/><SplitHorizontal>1</SplitHorizontal><TopRowBottomPane>1</TopRowBottomPane></WorksheetOptions></Worksheet></Workbook>");
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(false));
                }
                Kit.Avisar("Exportado: " + Path.GetFileName(d.FileName));
                Ui.Abrir("explorer.exe", "/select,\"" + d.FileName + "\"");
            }
            catch (Exception ex) { Dialogo.Aviso("Não foi possível exportar", ex.Message); }
        }
    }

    // ---------------------------------------------------------------- resultado por PC (ações em lote)
    public class ResultadoPc
    {
        public string Pc { get; set; }
        public string Situacao { get; set; }
        public string Tom { get; set; }
        public string Detalhe { get; set; }
        public string Usuario { get; set; }
    }

    public static class Lote
    {
        // Executa f em cada PC, mostra o progresso e grava o log de suporte. O botão vira "Parar" enquanto roda.
        public static void Rodar(Button botao, Registro reg, ProgressBar barra, IList<string> pcs, string acaoLog, Func<string, Res> f,
                                 Action<string, Res> aoItem = null, Action aoFim = null, int max = 10, string textoOk = "concluído")
        {
            if (pcs == null || pcs.Count == 0) { Dialogo.Aviso("Informe o computador", "Digite pelo menos um PC."); return; }
            Func<bool> ativo;
            if (botao != null && rodando.TryGetValue(botao, out ativo))
            {
                ativo(); botao.IsEnabled = false;
                reg.Aviso("Parando... os PCs em andamento ainda vão terminar.");
                return;
            }
            var textoOriginal = botao == null ? "" : (string)botao.Tag;
            int feitos = 0, oks = 0;
            var ini = DateTime.Now;
            if (barra != null) { barra.Visibility = Visibility.Visible; barra.Value = 0; }
            reg.Linha(acaoLog + " em " + pcs.Count + " PC(s)...", "titulo");
            Func<bool> cancelar = null;
            if (botao != null) Kit.TextoBotao(botao, "Parar");
            cancelar = Tarefa.Lote(pcs, pc =>
            {
                try { return f(pc) ?? Res.Falha("sem resposta"); }
                catch (Exception ex) { return Res.Falha(ex.Message); }
            }, (pc, r) =>
            {
                feitos++;
                if (r == null) r = Res.Falha("sem resposta");
                if (r.Ok) { oks++; reg.Ok(pc + " — " + (string.IsNullOrEmpty(r.Saida) || r.Saida.Contains("\n") ? textoOk : r.Saida) + (string.IsNullOrEmpty(r.Usuario) ? "" : " (" + r.Usuario + ")")); if (r.Saida.Contains("\n")) reg.Saida(r.Saida); }
                else reg.Erro(pc + " — " + r.Erro);
                if (!r.Ok && !string.IsNullOrEmpty(r.Saida)) reg.Saida(r.Saida);
                LogSuporte.Gravar(pc, string.IsNullOrEmpty(r.Usuario) ? "-" : r.Usuario, acaoLog.ToUpperInvariant(), r.Ok ? "OK" + (string.IsNullOrEmpty(r.Saida) || r.Saida.Contains("\n") ? "" : ": " + r.Saida) : "ERRO: " + r.Erro);
                if (barra != null) barra.Value = 100.0 * feitos / pcs.Count;
                if (aoItem != null) aoItem(pc, r);
            }, () =>
            {
                reg.Linha("Fim: " + oks + " de " + pcs.Count + " com sucesso · " + (int)(DateTime.Now - ini).TotalSeconds + " s", oks == pcs.Count ? "ok" : oks == 0 ? "erro" : "aviso");
                if (botao != null) { Kit.TextoBotao(botao, textoOriginal); botao.IsEnabled = true; }
                if (botao != null) rodando.Remove(botao);
                if (Janelas.Ilha != null) Janelas.Ilha.Avisar(acaoLog + ": " + oks + "/" + pcs.Count + " ok", 4);
                if (aoFim != null) aoFim();
            }, max);
            if (botao != null) rodando[botao] = cancelar;
        }

        static readonly Dictionary<Button, Func<bool>> rodando = new Dictionary<Button, Func<bool>>();
        public static bool Rodando(Button b) { return b != null && rodando.ContainsKey(b); }
    }
}
