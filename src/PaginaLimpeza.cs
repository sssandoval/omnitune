using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace OmniTune
{
    // Três passos: analisar, revisar e limpar
    public class PaginaLimpeza
    {
        public static PaginaLimpeza Atual;
        public readonly FrameworkElement Raiz;
        readonly TextBlock grande, pequeno;
        readonly WrapPanel botoes;
        readonly StackPanel lista;
        readonly Dictionary<ItemLimpeza, CheckBox> caixas = new Dictionary<ItemLimpeza, CheckBox>();
        Limpeza limpeza;
        Button btnLimpar;

        public PaginaLimpeza(Area a)
        {
            Atual = this;
            StackPanel corpo;
            Raiz = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));

            var topo = Kit.Cartao(corpo);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 16, 0) };
            grande = Kit.Add(sp, Kit.Texto("", "Texto", 20, true));
            pequeno = Kit.Add(sp, Kit.Texto("", "TextoSec", 12.5));
            pequeno.Margin = new Thickness(0, 3, 0, 0);
            g.Children.Add(sp);
            botoes = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, -8, 0) };
            Grid.SetColumn(botoes, 1);
            g.Children.Add(botoes);
            topo.Children.Add(g);

            lista = Kit.Cartao(corpo, "O que pode ser limpo");
            Agenda(corpo);
            Inicio();
        }

        void Botoes(params Button[] bs) { botoes.Children.Clear(); foreach (var b in bs) botoes.Children.Add(b); }

        // ---- passo 1
        void Inicio()
        {
            limpeza = new Limpeza();
            grande.Text = "Veja quanto dá para liberar";
            pequeno.Text = "A análise só lê os tamanhos. Nada é apagado sem você conferir antes.";
            Botoes(Kit.Botao(null, "Analisar", "\uE721", Analisar, "BtnDestaque"));
            Montar(0);
        }

        public void Analisar()
        {
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar"); return; }
            var l = new Limpeza();
            limpeza = l;
            Montar(0);
            grande.Text = "Analisando...";
            pequeno.Text = "Somando os tamanhos. Nada está sendo apagado.";
            Botoes();
            l.T = Tarefa.Rodar<bool>("Analisando o PC", t => { l.T = t; l.Analisar(); return true; }, r => Revisar(), e =>
            {
                Inicio();
                if (!(e is OperationCanceledException)) Dialogo.Aviso("Não foi possível analisar", e.Message);
            });
        }

        // ---- passo 2
        void Revisar()
        {
            btnLimpar = Kit.Botao(null, "Limpar", "\uEA99", Limpar, "BtnDestaque");
            Botoes(Kit.Botao(null, "Analisar de novo", "\uE72C", Analisar), btnLimpar);
            Montar(1);
            Somar();
        }

        List<ItemLimpeza> Marcados() { return limpeza.Itens.Where(i => caixas.ContainsKey(i) && caixas[i].IsChecked == true).ToList(); }

        void Somar()
        {
            var m = Marcados();
            double b = m.Sum(i => (double)i.Analise.Bytes);
            grande.Text = m.Count == 0 ? "Nada marcado" : b == 0 ? "Pronto para limpar" : Ui.Tamanho(b) + " para liberar";
            pequeno.Text = m.Count == 0 ? "Marque o que quer limpar." : m.Count + (m.Count == 1 ? " item marcado. " : " itens marcados. ") + "Confira a lista e clique em Limpar."
                + (App.EhAdministrador ? "" : " Sem administrador, alguns tamanhos aparecem menores.");
            btnLimpar.IsEnabled = m.Count > 0;
        }

        // ---- passo 3
        void Limpar()
        {
            var m = Marcados();
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar"); return; }
            foreach (var i in m.Where(x => x.Confirmar != null))
                if (!App.Simular && !Dialogo.Mostrar("Apagar: " + i.Nome + "?", i.Confirmar, "perigo", "Apagar", "Não apagar")) { caixas[i].IsChecked = false; return; }
            var l = limpeza;
            Botoes();
            foreach (var c in caixas.Values) c.IsEnabled = false;
            grande.Text = App.Simular ? "Simulando a limpeza..." : "Limpando...";
            pequeno.Text = "Arquivos em uso são pulados. O andamento aparece na barra de baixo.";
            bool parou = false;
            Tarefa.Rodar<bool>(App.Simular ? "Simulando a limpeza" : "Limpando o PC", t => { l.T = t; l.Limpar(m); parou = t.Cancelada; return true; }, r => Fim(m, parou), e =>
            {
                Inicio();
                Dialogo.Aviso("A limpeza parou", e.Message);
            });
        }

        void Fim(List<ItemLimpeza> m, bool parou)
        {
            long uso = m.Where(i => i.Feito != null).Sum(i => i.Feito.EmUso);
            grande.Text = App.Simular ? Ui.Tamanho(limpeza.Liberado) + " seriam liberados" : Ui.Tamanho(limpeza.Liberado) + " liberados";
            pequeno.Text = (parou ? "Cancelado no meio do caminho. " : "") + (App.Simular ? "Simulação: nada foi apagado. " : "")
                + (uso == 0 ? "" : uso.ToString("N0") + (uso == 1 ? " arquivo em uso foi pulado." : " arquivos em uso foram pulados."));
            var arq = limpeza.ArquivoLista;
            Botoes(Kit.Botao(null, "Ver a lista de arquivos", "\uE8A5", () => Ui.Abrir("notepad.exe", "\"" + arq + "\"")), Kit.Botao(null, "Analisar de novo", "\uE72C", Analisar, "BtnDestaque"));
            Montar(2);
        }

        // passo: 0 = antes da análise, 1 = revisar, 2 = resultado
        void Montar(int passo)
        {
            while (lista.Children.Count > 1) lista.Children.RemoveAt(1);
            ((TextBlock)lista.Children[0]).Text = passo == 2 ? "RESULTADO" : "O QUE PODE SER LIMPO";
            caixas.Clear();
            foreach (var i in limpeza.Itens)
            {
                var item = i;
                if (passo == 2 && i.Feito == null) continue;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var sp = new StackPanel();
                sp.Children.Add(Kit.Texto(i.Nome, "Texto", 13.5, true));
                if (passo < 2) sp.Children.Add(Kit.Texto(i.Desc, "TextoSec", 12));
                var obs = i.Obs;
                if (passo == 2 && i.Feito.EmUso > 0) obs = (obs + " " + i.Feito.EmUso.ToString("N0") + " em uso, " + Ui.Tamanho(i.Feito.BytesEmUso) + " ficaram.").Trim();
                if (passo == 2 && i.Feito.Negados > 0) obs = (obs + " " + i.Feito.Negados.ToString("N0") + " sem permissão, " + Ui.Tamanho(i.Feito.BytesNegados) + " ficaram.").Trim();
                if (passo > 0 && obs != "") { var o = Kit.Texto(obs, i.Falhou ? "Vermelho" : "Amarelo", 12); o.Margin = new Thickness(0, 2, 0, 0); sp.Children.Add(o); }
                g.Children.Add(sp);

                if (passo > 0)
                {
                    string tam = passo == 2 ? (i.Falhou ? "Não deu certo" : Ui.Tamanho(i.Feito.Bytes)) : i.SemTamanho ? "Só se sabe no fim" : i.Analise.Arquivos == 0 ? "Vazio" : Ui.Tamanho(i.Analise.Bytes);
                    var t = Kit.Texto(tam, i.Falhou && passo == 2 ? "Vermelho" : i.Existe ? "Texto" : "TextoSec", 14, i.Existe && !i.SemTamanho);
                    t.Margin = new Thickness(16, 0, 4, 0); t.VerticalAlignment = VerticalAlignment.Center; t.TextAlignment = TextAlignment.Right;
                    Grid.SetColumn(t, 1);
                    g.Children.Add(t);
                }

                if (passo == 2) { g.Margin = new Thickness(2, 8, 10, 8); lista.Children.Add(g); continue; }
                var c = new CheckBox { Style = Kit.S("Marcavel"), Content = g, IsChecked = i.Padrao && (passo == 0 || i.Existe), IsEnabled = passo == 1 && i.Existe, Margin = new Thickness(-8, 0, -8, 0) };
                System.Windows.Automation.AutomationProperties.SetName(c, i.Nome);
                if (passo == 1)
                {
                    c.Checked += (s, e) => Somar(); c.Unchecked += (s, e) => Somar();
                    if (i.Lugares.Count > 0) c.ToolTip = Lugares(i);
                    caixas[item] = c;
                }
                lista.Children.Add(c);
            }
        }

        static string Lugares(ItemLimpeza i)
        {
            var l = i.Lugares.OrderByDescending(x => x.Item2).Take(12).Select(x => Ui.Tamanho(x.Item2) + "   " + x.Item1).ToList();
            if (i.Lugares.Count > 12) l.Add("e mais " + (i.Lugares.Count - 12) + " pastas");
            return string.Join("\n", l);
        }

        // ---- limpeza automática
        void Agenda(Panel corpo)
        {
            var c = Kit.Cartao(corpo, "Limpeza automática");
            bool mexendo = false;
            CheckBox chave = null;
            var dias = new StackPanel { Visibility = Visibility.Collapsed };
            Action<bool> mudar = liga =>
            {
                if (mexendo) return;
                Action voltar = () => { mexendo = true; chave.IsChecked = !liga; mexendo = false; };
                // Depois do clique terminar: o diálogo espera a resposta e não pode travar o interruptor no meio
                chave.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (App.Simular) { voltar(); Dialogo.Mostrar("Simulação", "Aqui seria " + (liga ? "criada" : "removida") + " a tarefa semanal no Agendador do Windows. Nada foi mudado."); return; }
                    chave.IsEnabled = false;
                    Tarefa.Rodar<bool>(null, t => { if (liga) Agendamento.Ligar(Config.Atual.DiaLimpeza); else Agendamento.Desligar(); return true; },
                        r => { chave.IsEnabled = true; dias.Visibility = liga ? Visibility.Visible : Visibility.Collapsed; Principal.Atual.Avisar(liga ? "Limpeza semanal ligada" : "Limpeza semanal desligada"); },
                        e => { chave.IsEnabled = true; voltar(); Dialogo.Aviso("Não foi possível mudar a limpeza semanal", e.Message); });
                }));
            };
            chave = Kit.Interruptor(c, "Limpar toda semana", false, "Temporários, navegadores fechados, Windows Update, otimização de entrega e relatórios de erro. O cache de shader fica de fora, para não deixar os jogos lentos.", mudar);
            c.Children.Add(dias);
            Kit.Opcoes(dias, "Dia (ao meio-dia, ou assim que o PC ligar depois disso)", new[] { new[] { "Sunday", "Dom" }, new[] { "Monday", "Seg" }, new[] { "Tuesday", "Ter" }, new[] { "Wednesday", "Qua" }, new[] { "Thursday", "Qui" }, new[] { "Friday", "Sex" }, new[] { "Saturday", "Sáb" } },
                Config.Atual.DiaLimpeza, d =>
                {
                    if (App.Simular) return;
                    Config.Atual.DiaLimpeza = d; Config.Salvar();
                    Tarefa.Rodar<bool>(null, t => { Agendamento.Ligar(d); return true; }, r => Principal.Atual.Avisar("Dia da limpeza alterado"), e => Dialogo.Aviso("Não foi possível mudar o dia", e.Message));
                });
            chave.IsEnabled = false;
            Tarefa.Rodar<bool>(null, t => Agendamento.Ativo, a =>
            {
                mexendo = true; chave.IsChecked = a; mexendo = false;
                chave.IsEnabled = true;
                dias.Visibility = a ? Visibility.Visible : Visibility.Collapsed;
            }, null);
        }
    }
}
