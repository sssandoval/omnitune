using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace OmniTune
{
    public class PaginaInicio
    {
        public readonly FrameworkElement Raiz;
        readonly TextBlock nota, frase, cpuTxt, ramTxt, ramDet, ligado, proc, mem, video, placa;
        readonly ProgressBar cpuBarra, ramBarra;
        readonly StackPanel avisos, discos;
        readonly DispatcherTimer relogio;
        ResumoPc resumo;
        double ramUso;
        int batidas;

        public PaginaInicio(Area a)
        {
            StackPanel corpo;
            Raiz = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));

            // Saúde + atalhos
            var saude = Kit.Cartao(corpo);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nota = Kit.Texto("...", "TextoSec", 46, true);
            nota.MinWidth = 96; nota.VerticalAlignment = VerticalAlignment.Top; nota.Margin = new Thickness(2, -8, 18, 0);
            g.Children.Add(nota);
            var sp = new StackPanel();
            frase = Kit.Add(sp, Kit.Texto("Conferindo a saúde do PC...", "Texto", 16, true));
            avisos = Kit.Add(sp, new StackPanel { Margin = new Thickness(0, 6, 0, 0) });
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            saude.Children.Add(g);
            var l = Kit.Linha(saude, 14);
            l.Margin = new Thickness(0, 14, 0, -8);
            Kit.Botao(l, "Limpeza rápida", "\uEA99", LimpezaRapida, "BtnDestaque");
            Kit.Botao(l, "Liberar RAM", "\uE950", LiberarRam);
            Kit.Botao(l, "Modo jogo", "\uE7FC", () => Principal.Atual.Ir("jogos")).ToolTip = "Chega na fase 2";

            // Uso ao vivo
            var dois = Colunas(corpo);
            var cc = Metade(dois, 0, "Processador");
            cpuTxt = Kit.Add(cc, Kit.Texto("0%", "Texto", 26, true));
            cpuBarra = Kit.Add(cc, new ProgressBar { Style = Kit.S("Barra"), Margin = new Thickness(0, 8, 0, 8) });
            proc = Kit.Add(cc, Kit.Texto("Lendo...", "TextoSec", 12));
            var cr = Metade(dois, 1, "Memória");
            ramTxt = Kit.Add(cr, Kit.Texto("0%", "Texto", 26, true));
            ramBarra = Kit.Add(cr, new ProgressBar { Style = Kit.S("Barra"), Margin = new Thickness(0, 8, 0, 8) });
            ramDet = Kit.Add(cr, Kit.Texto("", "TextoSec", 12));

            discos = Kit.Cartao(corpo, "Discos");

            var pc = Kit.Cartao(corpo, "Este PC");
            Kit.Par(pc, "Windows", App.NomeWindows + " · " + App.DetalheWindows);
            mem = Kit.Par(pc, "Memória", "Lendo...");
            video = Kit.Par(pc, "Placa de vídeo", "Lendo...");
            placa = Kit.Par(pc, "Placa-mãe", "Lendo...");
            ligado = Kit.Par(pc, "Ligado há", "");

            Sistema.UsoCpu();
            AoVivo();
            MontarDiscos(Sistema.Discos());
            Tarefa.Rodar<ResumoPc>(null, t => Sistema.Resumo(), r =>
            {
                resumo = r;
                proc.Text = Ou(r.Processador); mem.Text = Ou(r.Memoria); video.Text = Ou(r.Video); placa.Text = Ou(r.Placa);
                Saude();
            }, e => { resumo = new ResumoPc(); proc.Text = mem.Text = video.Text = placa.Text = "Não disponível"; Saude(); });

            // Só mede com a página à vista: um otimizador não pode gastar processador à toa
            relogio = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            relogio.Tick += (s, e) =>
            {
                if (Principal.Atual.Janela.WindowState == WindowState.Minimized) return;
                AoVivo();
                if (++batidas % 15 == 0) { MontarDiscos(Sistema.Discos()); if (resumo != null) Saude(); }
            };
            Raiz.Loaded += (s, e) => { relogio.Start(); MontarDiscos(Sistema.Discos()); if (resumo != null) Saude(); };
            Raiz.Unloaded += (s, e) => relogio.Stop();
        }

        static string Ou(string t) { return t == "" ? "Não disponível" : t; }

        static Grid Colunas(Panel pai)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return Kit.Add(pai, g);
        }
        static StackPanel Metade(Grid g, int qual, string secao)
        {
            var p = new Grid();
            var sp = Kit.Cartao(p, secao);
            Grid.SetColumn(p, qual * 2);
            g.Children.Add(p);
            return sp;
        }

        void AoVivo()
        {
            double cpu = Sistema.UsoCpu(), total, livre;
            Sistema.Memoria(out total, out livre);
            ramUso = 100 * (total - livre) / Math.Max(1, total);
            cpuTxt.Text = cpu.ToString("0") + "%"; cpuBarra.Value = cpu;
            ramTxt.Text = ramUso.ToString("0") + "%"; ramBarra.Value = ramUso;
            ramDet.Text = Ui.Tamanho(total - livre) + " em uso de " + Ui.Tamanho(total);
            ligado.Text = Sistema.Duracao(Sistema.Ligado);
        }

        void MontarDiscos(List<DiscoInfo> ds)
        {
            while (discos.Children.Count > 1) discos.Children.RemoveAt(1);
            foreach (var d in ds)
            {
                var g = new Grid { Margin = new Thickness(2, 5, 0, 5) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
                g.Children.Add(Kit.Texto(d.Letra + (d.Nome == "" ? (d.DoWindows ? " Windows" : "") : " " + d.Nome), "Texto", 13, true, false));
                var b = new ProgressBar { Style = Kit.S("Barra"), Value = d.Uso, VerticalAlignment = VerticalAlignment.Center };
                bool cheio = 100 - d.Uso < (d.DoWindows ? 15 : 5);
                if (cheio) b.SetResourceReference(Control.ForegroundProperty, "Vermelho");
                Grid.SetColumn(b, 1); g.Children.Add(b);
                var t = Kit.Texto(Ui.Tamanho(d.Livre) + " livres de " + Ui.Tamanho(d.Total), cheio ? "Vermelho" : "TextoSec", 12);
                t.TextAlignment = TextAlignment.Right;
                Grid.SetColumn(t, 2); g.Children.Add(t);
                discos.Children.Add(g);
            }
        }

        void Saude()
        {
            var l = Sistema.Avisos(resumo, Sistema.Discos(), ramUso, Sistema.Ligado);
            int n = Math.Max(0, 100 - l.Sum(x => x.Pontos));
            nota.Text = n.ToString();
            nota.SetResourceReference(TextBlock.ForegroundProperty, n >= 85 ? "Verde" : n >= 60 ? "Amarelo" : "Vermelho");
            frase.Text = n >= 85 ? (l.Count == 0 ? "Tudo em ordem" : "O PC está bem") : n >= 60 ? "O PC precisa de atenção" : "O PC precisa de cuidados";
            avisos.Children.Clear();
            if (l.Count == 0) avisos.Children.Add(Kit.Texto("Nenhum problema encontrado em espaço, memória, discos e atualizações.", "TextoSec", 12.5));
            foreach (var a in l)
            {
                var t = Kit.Texto(a.Texto, "Texto", 13); t.Margin = new Thickness(0, 3, 0, 0);
                avisos.Children.Add(t);
                avisos.Children.Add(Kit.Texto(a.Dica, "TextoSec", 12));
            }
        }

        static void LimpezaRapida()
        {
            Principal.Atual.Ir("limpeza");
            PaginaLimpeza.Atual.Analisar();
        }

        void LiberarRam()
        {
            Tarefa.Rodar<long>("Liberando memória", t => Sistema.LiberarRam(), b =>
            {
                AoVivo();
                if (App.Simular) { Principal.Atual.Avisar("Simulação: a memória não foi mexida"); return; }
                var txt = b > 0 ? Ui.Tamanho(b) + " de memória liberados" : "A memória já estava enxuta";
                Principal.Atual.Avisar(txt);
                Historico.Registrar("ram", "Liberar RAM", txt + ". Nenhum programa foi fechado.");
            });
        }
    }
}
