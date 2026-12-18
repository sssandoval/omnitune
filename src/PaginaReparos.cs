using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace OmniTune
{
    public class PaginaReparos
    {
        public readonly FrameworkElement Raiz;
        readonly FrameworkElement painel;
        readonly TextBlock titulo, estado;
        readonly TextBox saida;
        readonly Button cancelar, copiar;
        readonly List<Button> botoes = new List<Button>();
        readonly DispatcherTimer relogio;
        CheckBox agendar;
        bool lendo;

        // As linhas chegam de outra thread; a tela busca todas de uma vez, umas 8 vezes por segundo
        readonly object trava = new object();
        readonly List<string> linhas = new List<string>();
        bool ultimaParcial, mudou;

        public PaginaReparos(Area a)
        {
            StackPanel corpo;
            Raiz = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));

            var quadro = new StackPanel { Visibility = Visibility.Collapsed };
            corpo.Children.Add(quadro);
            painel = quadro;
            var p = Kit.Cartao(quadro);
            titulo = Kit.Add(p, Kit.Texto("", "Texto", 16, true));
            estado = Kit.Add(p, Kit.Texto("", "TextoSec", 13));
            estado.Margin = new Thickness(0, 3, 0, 10);
            saida = new TextBox
            {
                IsReadOnly = true, Height = 230, FontFamily = new FontFamily("Consolas"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(10, 8, 10, 8),
                BorderThickness = new Thickness(1), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top
            };
            saida.Background = Brushes.Transparent;
            saida.SetResourceReference(Control.ForegroundProperty, "TextoSec");
            saida.SetResourceReference(Control.BorderBrushProperty, "TextoFraco");
            System.Windows.Automation.AutomationProperties.SetName(saida, "Saída do reparo");
            p.Children.Add(saida);
            var l = Kit.Linha(p, 12); l.Margin = new Thickness(0, 12, 0, -8);
            cancelar = Kit.Botao(l, "Cancelar reparo", "\uE711", () => { if (Tarefa.Atual != null) Tarefa.Atual.Cancelar(); });
            copiar = Kit.Botao(l, "Copiar a saída", "\uE8C8", () =>
            {
                try { Clipboard.SetDataObject(saida.Text, true); Principal.Atual.Avisar("Saída copiada"); }
                catch { Principal.Atual.Avisar("Outro programa está usando a área de transferência. Tente de novo."); }
            });

            StackPanel c = null; string grupo = null;
            foreach (var r in Reparos.Todos())
            {
                if (r.Grupo != grupo) { c = Kit.Cartao(corpo, r.Grupo); grupo = r.Grupo; }
                c.Children.Add(Linha(r));
            }
            agendar = Kit.Interruptor(c, "Verificar o disco do Windows ao reiniciar", false, "Verificação completa, que conserta o que não dá com o Windows ligado. Na próxima vez que ligar, o PC demora de alguns minutos a mais de uma hora.", v =>
            {
                if (!lendo) Raiz.Dispatcher.BeginInvoke(new Action(() => MudarAgenda(v)));   // espera o clique terminar
            });

            relogio = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            relogio.Tick += (s, e) => Mostrar();
            Raiz.Loaded += (s, e) => LerAgenda();
            Historico.Mudou += () => { if (Raiz.IsLoaded) LerAgenda(); };
        }

        FrameworkElement Linha(Reparo r)
        {
            var g = new Grid { Margin = new Thickness(2, 8, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            var ic = Ui.Glifo(r.Glifo, 17, null);
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.SetResourceReference(TextBlock.ForegroundProperty, "Destaque");
            g.Children.Add(ic);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Kit.Texto(r.Nome, "Texto", 13.5, true));
            sp.Children.Add(Kit.Texto(r.Faz, "TextoSec", 12));
            if (r.Aviso != "") sp.Children.Add(Kit.Texto(r.Aviso, "TextoSec", 12));
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            var b = Kit.Botao(null, r.Botao, null, () => Comecar(r));
            b.Margin = new Thickness(14, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center; b.HorizontalAlignment = HorizontalAlignment.Right;
            System.Windows.Automation.AutomationProperties.SetName(b, r.Botao + ": " + r.Nome);
            Grid.SetColumn(b, 2); g.Children.Add(b);
            botoes.Add(b);
            return g;
        }

        void Comecar(Reparo r)
        {
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar"); return; }
            if (r.Confirmar != null && !Dialogo.Mostrar(r.Nome + "?", r.Confirmar, "aviso", r.Botao, "Cancelar")) return;
            lock (trava) { linhas.Clear(); ultimaParcial = false; mudou = true; }
            titulo.Text = r.Nome;
            Estado(App.Simular ? "Simulando..." : "Trabalhando. Dá para usar outras áreas enquanto isso.", "TextoSec");
            painel.Visibility = Visibility.Visible;
            ((ScrollViewer)Raiz).ScrollToTop();
            Ocupado(true);
            Tarefa.Rodar<Resultado>(r.Nome, t => Reparos.Executar(r, new Execucao { T = t, Saida = Receber }), x =>
            {
                Ocupado(false);
                Estado(x.Texto, x.Tipo == "ok" ? "Verde" : "Amarelo");
                Principal.Atual.Avisar(x.Tipo == "ok" ? "Terminou: " + r.Nome : r.Nome + ": veja o resultado em Reparos");
            }, e =>
            {
                Ocupado(false);
                bool cancelou = e is OperationCanceledException;
                Estado(cancelou ? "Cancelado. Pode começar de novo quando quiser." : "Não deu certo. " + e.Message, cancelou ? "TextoSec" : "Vermelho");
            });
        }

        void Ocupado(bool sim)
        {
            foreach (var b in botoes) b.IsEnabled = !sim;
            agendar.IsEnabled = !sim;
            cancelar.Visibility = sim ? Visibility.Visible : Visibility.Collapsed;
            copiar.Visibility = sim ? Visibility.Collapsed : Visibility.Visible;
            if (sim) relogio.Start(); else { relogio.Stop(); Mostrar(); }
        }

        void Estado(string texto, string cor) { estado.Text = texto; estado.SetResourceReference(TextBlock.ForegroundProperty, cor); }

        void Receber(string texto, bool parcial)
        {
            lock (trava)
            {
                if (ultimaParcial) linhas.RemoveAt(linhas.Count - 1);   // a linha de progresso é trocada, não repetida
                if (texto.Trim() != "" || (linhas.Count > 0 && linhas[linhas.Count - 1] != "")) { linhas.Add(texto.Trim() == "" ? "" : texto); ultimaParcial = parcial; } else ultimaParcial = false;
                if (linhas.Count > 2000) linhas.RemoveRange(0, 500);
                mudou = true;
            }
        }

        void Mostrar()
        {
            string t;
            lock (trava) { if (!mudou) return; mudou = false; t = string.Join("\r\n", linhas); }
            saida.Text = t;
            saida.ScrollToEnd();
        }

        // ---------------------------------------------------------------- verificação ao reiniciar
        void LerAgenda()
        {
            Tarefa.Rodar<bool>(null, t => Reparos.EstaAgendado, v => { lendo = true; agendar.IsChecked = v; lendo = false; }, e => agendar.IsEnabled = false);
        }

        void MudarAgenda(bool ligar)
        {
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar"); LerAgenda(); return; }
            if (ligar && !Dialogo.Mostrar("Verificar ao reiniciar?", "Na próxima vez que o PC ligar, o Windows verifica o disco antes de abrir. Pode levar mais de uma hora e não deve ser interrompido.\n\nSe mudar de ideia, é só desligar aqui ou apertar uma tecla quando o aviso aparecer.", "aviso", "Agendar", "Cancelar")) { LerAgenda(); return; }
            Tarefa.Rodar<string>(ligar ? "Agendando a verificação do disco" : "Cancelando a verificação do disco", t => Reparos.Agendar(ligar), r =>
            {
                Principal.Atual.Avisar(App.Simular ? "Simulação: a verificação não foi agendada" : ligar ? "O disco vai ser verificado quando o PC reiniciar" : "Verificação do disco cancelada");
                LerAgenda();
            }, e => { Dialogo.Aviso("Não deu certo", e.Message); LerAgenda(); });
        }
    }
}
