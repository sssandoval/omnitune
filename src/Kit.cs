using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace OmniTune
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
            b.Child = Ui.Glifo(glifo, tam * 0.43, Brushes.White);
            return b;
        }

        // Cabeçalho de página: ícone colorido + título + subtítulo
        public static FrameworkElement Cabecalho(string titulo, string sub, string glifo, string cor)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(Tile(glifo, cor));
            var t = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(new TextBlock { Text = titulo, Style = S("Titulo") });
            if (!string.IsNullOrEmpty(sub)) t.Children.Add(new TextBlock { Text = sub, Style = S("Subtitulo") });
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        // Página rolável com largura máxima confortável
        public static ScrollViewer Rolagem(out StackPanel corpo, double maxLargura = 1100)
        {
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            corpo = new StackPanel { Margin = new Thickness(34, 4, 30, 28), MaxWidth = maxLargura };
            sv.Content = corpo;
            return sv;
        }

        public static StackPanel Cartao(Panel pai, string secao = null, string desc = null)
        {
            var b = new Border { Style = S("Cartao"), Margin = new Thickness(0, 0, 0, 14) };
            var sp = new StackPanel();
            if (!string.IsNullOrEmpty(secao)) sp.Children.Add(new TextBlock { Text = secao.ToUpperInvariant(), Style = S("Secao") });
            if (!string.IsNullOrEmpty(desc)) { var d = Texto(desc, "TextoSec", 12.5); d.Margin = new Thickness(2, 0, 0, 10); sp.Children.Add(d); }
            b.Child = sp;
            Add(pai, b);
            return sp;
        }

        public static TextBlock Rotulo(Panel pai, string t)
        {
            var r = Texto(t, "TextoSec", 12, true);
            r.Margin = new Thickness(2, 12, 0, 6);
            return Add(pai, r);
        }

        public static CheckBox Interruptor(Panel pai, string texto, bool valor, string dica, Action<bool> mudou)
        {
            var c = new CheckBox { Style = S("Interruptor"), IsChecked = valor, Margin = new Thickness(-8, 2, -8, 2) };
            var sp = new StackPanel();
            sp.Children.Add(Texto(texto));
            if (dica != null) sp.Children.Add(Texto(dica, "TextoSec", 12));
            c.Content = sp;
            System.Windows.Automation.AutomationProperties.SetName(c, texto);
            // Checked/Unchecked em vez de Click: também vale para leitor de tela
            c.Checked += (s, e) => mudou(true);
            c.Unchecked += (s, e) => mudou(false);
            return Add(pai, c);
        }

        // Escolha única em "segmentos". pares: {valor, texto}
        public static void Opcoes(Panel pai, string rotulo, string[][] pares, string inicial, Action<string> mudou)
        {
            if (rotulo != null) Rotulo(pai, rotulo);
            var borda = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left };
            borda.SetResourceReference(Border.BackgroundProperty, "Campo");
            var wp = new WrapPanel();
            borda.Child = wp;
            string grupo = "op" + Guid.NewGuid().ToString("N");
            foreach (var p in pares)
            {
                var rb = new RadioButton { Style = S("Segmento"), GroupName = grupo, Content = p[1], Tag = p[0], IsChecked = p[0] == inicial };
                rb.Checked += (s, e) => mudou((string)((RadioButton)s).Tag);
                wp.Children.Add(rb);
            }
            Add(pai, borda);
        }

        public static Button Botao(Panel pai, string texto, string glifo, Action clique, string estilo = "Btn")
        {
            var b = new Button { Style = S(estilo), Margin = new Thickness(0, 0, 8, 8) };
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
            System.Windows.Automation.AutomationProperties.SetName(b, texto);
            b.Click += (s, e) =>
            {
                try { clique(); }
                catch (Exception ex) { App.Log(ex.ToString()); Dialogo.Aviso("Algo deu errado", ex.Message); }
            };
            return Add(pai, b);
        }

        // Etiqueta pequena ao lado de um nome
        public static Border Selo(string texto, string cor)
        {
            var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.SetResourceReference(Border.BackgroundProperty, cor + "Suave");
            b.Child = Texto(texto, cor, 11, true);
            return b;
        }

        public static void TextoBotao(Button b, string texto) { ((TextBlock)((StackPanel)b.Content).Children.OfType<TextBlock>().Last()).Text = texto; System.Windows.Automation.AutomationProperties.SetName(b, texto); }

        public static WrapPanel Linha(Panel pai, double topo = 10)
        {
            return Add(pai, new WrapPanel { Margin = new Thickness(0, topo, 0, 0) });
        }

        // Linha "chave: valor" para fichas de informação. Devolve o texto do valor, para preencher depois.
        public static TextBlock Par(Panel pai, string chave, string valor)
        {
            var g = new Grid { Margin = new Thickness(2, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(Texto(chave, "TextoSec", 12.5));
            var tb = Texto(string.IsNullOrEmpty(valor) ? "—" : valor, "Texto", 13, true);
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);
            pai.Children.Add(g);
            return tb;
        }
    }
}
