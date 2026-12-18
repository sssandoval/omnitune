using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace OmniTune
{
    public class Registro { public string Quando = "", Tipo = "", Titulo = "", Detalhe = ""; }
    public class DadosHistorico { public List<Registro> Itens = new List<Registro>(); }

    // O que o OmniTune fez neste PC. Na fase 2 os ajustes também guardam aqui o valor anterior, para desfazer.
    public static class Historico
    {
        static readonly object trava = new object();
        static string Arquivo { get { return Path.Combine(App.PastaDados, "historico.json"); } }
        public static event Action Mudou;

        public static List<Registro> Ler() { var d = Json.Ler<DadosHistorico>(Arquivo); return d == null || d.Itens == null ? new List<Registro>() : d.Itens; }

        public static void Registrar(string tipo, string titulo, string detalhe)
        {
            lock (trava)
            {
                // Lê de novo antes de gravar: a limpeza agendada pode ter escrito enquanto a janela estava aberta
                var l = Ler();
                l.Insert(0, new Registro { Quando = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), Tipo = tipo, Titulo = titulo, Detalhe = detalhe });
                Json.Gravar(Arquivo, new DadosHistorico { Itens = l.Take(500).ToList() });
            }
            if (Mudou != null && Application.Current != null) Application.Current.Dispatcher.BeginInvoke(Mudou);
        }

        public static FrameworkElement Pagina(Area a)
        {
            StackPanel corpo;
            var sv = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));
            var c = Kit.Cartao(corpo);
            Action montar = () => Montar(c);
            Mudou += montar;
            sv.Loaded += (s, e) => montar();   // a cada entrada na página, para pegar também a limpeza agendada
            return sv;
        }

        static void Montar(StackPanel c)
        {
            c.Children.Clear();
            var l = Ler();
            if (l.Count == 0)
            {
                c.Children.Add(Kit.Texto("Nada feito até agora", "Texto", 15, true));
                var d = Kit.Texto("As limpezas aparecem aqui com a data e o que saiu. Os ajustes de desempenho, quando chegarem, terão também o botão Desfazer.", "TextoSec");
                d.Margin = new Thickness(0, 4, 0, 0);
                c.Children.Add(d);
                return;
            }
            foreach (var r in l.Take(100))
            {
                var g = new Grid { Margin = new Thickness(2, 7, 2, 7) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var ic = Ui.Glifo(r.Tipo == "ram" ? "\uE950" : "\uEA99", 16, null);
                ic.HorizontalAlignment = HorizontalAlignment.Left;
                ic.SetResourceReference(TextBlock.ForegroundProperty, "Destaque");
                g.Children.Add(ic);
                var sp = new StackPanel();
                sp.Children.Add(Kit.Texto(r.Titulo, "Texto", 13.5, true));
                sp.Children.Add(Kit.Texto(r.Detalhe, "TextoSec", 12));
                Grid.SetColumn(sp, 1); g.Children.Add(sp);
                DateTime q;
                var dt = Kit.Texto(DateTime.TryParse(r.Quando, out q) ? q.ToString("dd/MM/yyyy HH:mm") : r.Quando, "TextoSec", 12);
                dt.Margin = new Thickness(16, 1, 0, 0);
                Grid.SetColumn(dt, 2); g.Children.Add(dt);
                c.Children.Add(g);
            }
        }
    }
}
