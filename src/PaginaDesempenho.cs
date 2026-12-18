using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace OmniTune
{
    public class PaginaDesempenho
    {
        class Linha { public Ajuste A; public string Motivo; public bool Feito; public Registro Reg; public CheckBox Caixa; }

        public readonly FrameworkElement Raiz;
        readonly StackPanel lista;
        readonly TextBlock resumo;
        readonly Button aplicar;
        List<Linha> linhas = new List<Linha>();
        bool lendo, denovo;

        public PaginaDesempenho(Area a)
        {
            StackPanel corpo;
            Raiz = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));
            var topo = Kit.Cartao(corpo);
            resumo = Kit.Add(topo, Kit.Texto("Lendo como o Windows está...", "Texto", 16, true));
            var ex = Kit.Add(topo, Kit.Texto("Marque o que quer mudar. O valor anterior fica guardado e dá para desfazer a qualquer momento.", "TextoSec", 12.5));
            ex.Margin = new Thickness(0, 3, 0, 0);
            var l = Kit.Linha(topo, 14); l.Margin = new Thickness(0, 14, 0, -8);
            aplicar = Kit.Botao(l, "Aplicar marcados", "\uE73E", Aplicar, "BtnDestaque");
            Kit.Botao(l, "Marcar recomendados", null, () => Marcar(x => x.Recomendado));
            Kit.Botao(l, "Marcar máximo desempenho", null, () => Marcar(x => x.Maximo));
            Kit.Botao(l, "Desfazer tudo", "\uE7A7", Historico.PedirDesfazerTudo);
            Kit.Botao(l, "Liberar RAM", "\uE950", Memoria.Liberar);
            lista = Kit.Cartao(corpo, "Ajustes");
            Raiz.Loaded += (s, e) => Ler();
            Historico.Mudou += () => { if (Raiz.IsLoaded) Ler(); };
        }

        void Ler()
        {
            if (lendo) { denovo = true; return; }
            lendo = true;
            Tarefa.Rodar<List<Linha>>(null, t =>
            {
                var l = new List<Linha>();
                foreach (var a in Ajustes.Todos())
                {
                    var x = new Linha { A = a, Reg = Historico.Ativo(a.Id) };
                    try
                    {
                        x.Motivo = a.Indisponivel == null ? null : a.Indisponivel();
                        x.Feito = x.Motivo == null && a.Faltando().Count == 0;
                    }
                    catch (Exception ex) { x.Motivo = "Não foi possível ler: " + ex.Message; App.Log("Ler ajuste " + a.Id + ": " + ex.Message); }
                    l.Add(x);
                }
                return l;
            }, Montar, e => { lendo = false; resumo.Text = "Não foi possível ler os ajustes"; });
        }

        void Montar(List<Linha> l)
        {
            lendo = false;
            if (denovo) { denovo = false; Ler(); return; }
            // O que a pessoa já tinha marcado continua marcado depois de reler
            var marcados = linhas.Where(x => x.Caixa != null && x.Caixa.IsChecked == true).Select(x => x.A.Id).ToList();
            linhas = l;
            while (lista.Children.Count > 1) lista.Children.RemoveAt(1);
            foreach (var x in l) lista.Children.Add(Fazer(x, marcados.Contains(x.A.Id)));
            int n = l.Count(x => x.Feito);
            resumo.Text = n + " de " + l.Count(x => x.Motivo == null) + " ajustes já estão ativos";
            Contar();
        }

        FrameworkElement Fazer(Linha x, bool marcado)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
            var sp = new StackPanel();
            var nome = new WrapPanel();
            nome.Children.Add(Kit.Texto(x.A.Nome, "Texto", 13.5, true));
            if (x.Feito) nome.Children.Add(Kit.Selo("Ativo", "Verde"));
            if (x.A.Reiniciar && !x.Feito && x.Motivo == null) nome.Children.Add(Kit.Selo("Pede reinício", "Amarelo"));
            sp.Children.Add(nome);
            sp.Children.Add(Kit.Texto(x.A.Faz, "TextoSec", 12));
            if (x.Motivo != null) sp.Children.Add(Kit.Texto(x.Motivo, "Amarelo", 12));
            else
            {
                sp.Children.Add(Kit.Texto("Ganho: " + x.A.Ganho, "TextoSec", 12));
                sp.Children.Add(Kit.Texto("Risco: " + x.A.Risco, "TextoSec", 12));
            }
            x.Caixa = new CheckBox { Style = Kit.S("Marcavel"), Content = sp, IsEnabled = x.Motivo == null && !x.Feito, Margin = new Thickness(-8, 0, 0, 0) };
            x.Caixa.IsChecked = marcado && x.Caixa.IsEnabled;
            System.Windows.Automation.AutomationProperties.SetName(x.Caixa, x.A.Nome);
            x.Caixa.Checked += (s, e) =>
            {
                if (x.A.Grupo != "") foreach (var o in linhas.Where(o => o != x && o.A.Grupo == x.A.Grupo)) o.Caixa.IsChecked = false;
                Contar();
            };
            x.Caixa.Unchecked += (s, e) => Contar();
            g.Children.Add(x.Caixa);
            if (x.Reg != null)
            {
                var b = Kit.Botao(null, "Desfazer", null, () => Historico.PedirDesfazer(x.Reg));
                b.Height = 30; b.Margin = new Thickness(0); b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(b, 1); g.Children.Add(b);
            }
            return g;
        }

        void Contar() { aplicar.IsEnabled = linhas.Any(x => x.Caixa != null && x.Caixa.IsChecked == true); }

        void Marcar(Func<Ajuste, bool> quais)
        {
            foreach (var x in linhas) x.Caixa.IsChecked = x.Caixa.IsEnabled && quais(x.A);
            if (!linhas.Any(x => x.Caixa.IsChecked == true)) Principal.Atual.Avisar("Todos os ajustes dessa lista já estão ativos");
        }

        void Aplicar()
        {
            var m = linhas.Where(x => x.Caixa.IsChecked == true).Select(x => x.A).ToList();
            if (m.Count == 0) return;
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar"); return; }
            if (App.Simular || PontoRestauracao.Resolvido) { Rodar(m); return; }
            if (!PontoRestauracao.ProtecaoLigada)
            {
                if (!Dialogo.Mostrar("Sem ponto de restauração", "A Proteção do Sistema do Windows está desligada no disco " + Locais.Disco.TrimEnd('\\') + ", então não dá para criar um ponto de restauração.\n\nO botão Desfazer do OmniTune funciona mesmo assim. Quer continuar?", "aviso", "Continuar sem ele", "Cancelar")) return;
                PontoRestauracao.Resolvido = true;
                Rodar(m);
                return;
            }
            Tarefa.Rodar<bool>("Criando um ponto de restauração", t => { PontoRestauracao.Criar(); return true; }, r => { PontoRestauracao.Resolvido = true; Rodar(m); }, e =>
            {
                if (!Dialogo.Mostrar("Sem ponto de restauração", e.Message + "\n\nO botão Desfazer do OmniTune funciona mesmo assim. Quer continuar?", "aviso", "Continuar sem ele", "Cancelar")) return;
                PontoRestauracao.Resolvido = true;
                Rodar(m);
            });
        }

        void Rodar(List<Ajuste> m)
        {
            Tarefa.Rodar<List<string>>(App.Simular ? "Simulando os ajustes" : "Aplicando os ajustes", t => Ajustes.Aplicar(m, t), r =>
            {
                foreach (var x in linhas) x.Caixa.IsChecked = false;
                Ler();
                bool ruim = r.Any(x => x.StartsWith("Não deu certo"));
                Dialogo.Mostrar(App.Simular ? "Simulação: nada foi mudado" : ruim ? "Parte não deu certo" : "Ajustes aplicados", string.Join("\n", r.Select(x => "• " + x)), ruim ? "aviso" : App.Simular ? "info" : "ok");
            });
        }
    }

    public static class Memoria
    {
        public static void Liberar()
        {
            Tarefa.Rodar<long>("Liberando memória", t => Sistema.LiberarRam(), b =>
            {
                if (App.Simular) { Principal.Atual.Avisar("Simulação: a memória não foi mexida"); return; }
                var txt = b > 0 ? Ui.Tamanho(b) + " de memória liberados" : "A memória já estava enxuta";
                Principal.Atual.Avisar(txt);
                Historico.Registrar("ram", "Liberar RAM", txt + ". Nenhum programa foi fechado.");
            });
        }
    }
}
