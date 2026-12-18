using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace OmniTune
{
    public class Registro
    {
        public string Id = "", Quando = "", Tipo = "", Titulo = "", Detalhe = "", Origem = "";
        public List<Valor> Anterior = new List<Valor>();   // vazio = não tem o que desfazer (limpeza, RAM)
        public bool Desfeito;
        public bool DaParaDesfazer { get { return !Desfeito && Anterior != null && Anterior.Count > 0; } }
    }
    public class DadosHistorico { public List<Registro> Itens = new List<Registro>(); }

    // O que o OmniTune fez neste PC, com o valor anterior de cada mudança para poder desfazer
    public static class Historico
    {
        static string Arquivo { get { return Path.Combine(App.PastaDados, "historico.json"); } }
        public static event Action Mudou;

        public static List<Registro> Ler() { var d = Json.Ler<DadosHistorico>(Arquivo); return d == null || d.Itens == null ? new List<Registro>() : d.Itens; }

        // A limpeza agendada pode escrever ao mesmo tempo que a janela: um por vez, sempre lendo de novo antes de gravar
        static void Alterar(Action<List<Registro>> f)
        {
            using (var m = new Mutex(false, "OmniTune.Historico"))
            {
                bool meu = false;
                try
                {
                    try { meu = m.WaitOne(10000); } catch (AbandonedMutexException) { meu = true; }
                    if (!meu) throw new Exception("O histórico está ocupado. Tente de novo.");
                    var l = Ler();
                    f(l);
                    // Corta os antigos, mas nunca um que ainda dá para desfazer
                    int n = 0;
                    l = l.Where(r => n++ < 500 || r.DaParaDesfazer).ToList();
                    if (!Json.Gravar(Arquivo, new DadosHistorico { Itens = l })) throw new Exception("Não foi possível gravar o histórico em " + App.PastaDados + ".");
                }
                finally { if (meu) m.ReleaseMutex(); }
            }
            if (Mudou != null && Application.Current != null) Application.Current.Dispatcher.BeginInvoke(Mudou);
        }

        static Registro Novo(string tipo, string titulo, string detalhe)
        {
            return new Registro { Id = Guid.NewGuid().ToString("N"), Quando = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), Tipo = tipo, Titulo = titulo, Detalhe = detalhe };
        }

        public static void Registrar(string tipo, string titulo, string detalhe)
        {
            try { Alterar(l => l.Insert(0, Novo(tipo, titulo, detalhe))); } catch (Exception ex) { App.Log("Histórico: " + ex.Message); }
        }

        // Dá erro se não conseguir guardar: sem o valor anterior salvo, a mudança não pode acontecer
        public static Registro RegistrarMudanca(string tipo, string origem, string titulo, string detalhe, List<Valor> anterior)
        {
            var r = Novo(tipo, titulo, detalhe); r.Origem = origem; r.Anterior = anterior;
            Alterar(l => l.Insert(0, r));
            return r;
        }

        public static void Remover(string id) { Alterar(l => l.RemoveAll(r => r.Id == id)); }

        public static Registro Ativo(string origem) { return Ler().FirstOrDefault(r => r.Origem == origem && r.DaParaDesfazer); }

        // ---------------------------------------------------------------- desfazer (fora da interface)
        public static void Desfazer(Registro r)
        {
            var l = Ler(); int i = l.FindIndex(x => x.Id == r.Id);
            if (i < 0 || !l[i].DaParaDesfazer) return;
            if (ModoJogo.Ativo && r.Anterior.Any(v => v.Tipo == "energia")) throw new Exception("Desligue o Modo jogo antes de mudar o plano de energia.");
            // Uma mudança mais nova no mesmo lugar tem que sair primeiro, senão ela devolveria depois um valor errado
            var nova = l.Take(i).FirstOrDefault(x => x.DaParaDesfazer && x.Anterior.Any(a => r.Anterior.Any(b => a.MesmoLugar(b))));
            if (nova != null) throw new Exception("Desfaça primeiro a mudança mais nova: " + nova.Titulo + ".");
            foreach (var v in Enumerable.Reverse(r.Anterior)) if (!v.Ler().Igual(v)) v.Gravar();
            Alterar(x => { var y = x.FirstOrDefault(z => z.Id == r.Id); if (y != null) y.Desfeito = true; });
        }

        // Da mais nova para a mais antiga, até o PC voltar ao que era antes do OmniTune
        public static List<string> DesfazerTudo(Tarefa t)
        {
            var erros = new List<string>();
            foreach (var r in Ler().Where(x => x.DaParaDesfazer).ToList())
            {
                if (t.Cancelada) break;
                t.Progresso(-1, "Desfazendo: " + r.Titulo);
                try { Desfazer(r); } catch (Exception ex) { App.Log("Desfazer " + r.Titulo + ": " + ex); erros.Add(r.Titulo + ": " + ex.Message); }
            }
            return erros;
        }

        // ---- botões (na interface)
        public static void PedirDesfazer(Registro r)
        {
            if (App.Simular) { Dialogo.Mostrar("Simulação", "Aqui \"" + r.Titulo + "\" voltaria ao valor anterior. Nada foi mudado."); return; }
            Tarefa.Rodar<bool>("Desfazendo: " + r.Titulo, t => { Desfazer(r); return true; }, x => Principal.Atual.Avisar("Desfeito: " + r.Titulo));
        }

        public static void PedirDesfazerTudo()
        {
            var l = Ler().Where(r => r.DaParaDesfazer).ToList();
            if (l.Count == 0) { Dialogo.Mostrar("Nada para desfazer", "O OmniTune não tem nenhuma mudança ativa neste PC."); return; }
            if (!Dialogo.Mostrar("Desfazer tudo?", (l.Count == 1 ? "1 mudança volta" : l.Count + " mudanças voltam") + " ao valor de antes do OmniTune:\n\n" + string.Join("\n", l.Take(12).Select(r => "• " + r.Titulo)) + (l.Count > 12 ? "\n• e mais " + (l.Count - 12) : ""), "aviso", "Desfazer tudo", "Cancelar")) return;
            if (App.Simular) { Principal.Atual.Avisar("Simulação: nada foi desfeito"); return; }
            Tarefa.Rodar<List<string>>("Desfazendo tudo", DesfazerTudo, e =>
            {
                if (e.Count > 0) Dialogo.Aviso("Parte não voltou", string.Join("\n", e));
                else Principal.Atual.Avisar("Tudo desfeito. Reinicie o PC para terminar.");
            });
        }

        // ---------------------------------------------------------------- página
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

        static string Glifo(string tipo)
        {
            switch (tipo) { case "ram": return "\uE950"; case "ajuste": return "\uEC4A"; case "inicio": return "\uE7E8"; case "jogo": return "\uE7FC"; case "agenda": return "\uE787"; case "reparo": return "\uE90F"; }
            return "\uEA99";
        }

        static void Montar(StackPanel c)
        {
            c.Children.Clear();
            var l = Ler();
            if (l.Count == 0)
            {
                c.Children.Add(Kit.Texto("Nada feito até agora", "Texto", 15, true));
                var d = Kit.Texto("Limpezas e ajustes aparecem aqui com a data. O que muda o Windows tem o botão Desfazer.", "TextoSec");
                d.Margin = new Thickness(0, 4, 0, 0);
                c.Children.Add(d);
                return;
            }
            int n = l.Count(r => r.DaParaDesfazer);
            if (n > 0)
            {
                var topo = Kit.Linha(c, 0);
                Kit.Botao(topo, "Desfazer tudo (" + n + ")", "\uE7A7", PedirDesfazerTudo);
            }
            foreach (var r in l.Where((x, i) => i < 100 || x.DaParaDesfazer))
            {
                var reg = r;
                var g = new Grid { Margin = new Thickness(2, 7, 2, 7) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
                var ic = Ui.Glifo(Glifo(r.Tipo), 16, null);
                ic.HorizontalAlignment = HorizontalAlignment.Left;
                ic.SetResourceReference(TextBlock.ForegroundProperty, r.Desfeito ? "TextoFraco" : "Destaque");
                g.Children.Add(ic);
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(Kit.Texto(r.Titulo, r.Desfeito ? "TextoSec" : "Texto", 13.5, true));
                sp.Children.Add(Kit.Texto(r.Detalhe, "TextoSec", 12));
                Grid.SetColumn(sp, 1); g.Children.Add(sp);
                DateTime q;
                var dt = Kit.Texto(DateTime.TryParse(r.Quando, out q) ? q.ToString("dd/MM/yyyy HH:mm") : r.Quando, "TextoSec", 12);
                dt.Margin = new Thickness(16, 0, 0, 0); dt.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(dt, 2); g.Children.Add(dt);
                FrameworkElement fim = null;
                if (r.DaParaDesfazer) { var b = Kit.Botao(null, "Desfazer", null, () => PedirDesfazer(reg)); b.Height = 30; b.Margin = new Thickness(14, 0, 0, 0); fim = b; }
                else if (r.Desfeito) { fim = Kit.Texto("Desfeito", "TextoSec", 12); fim.HorizontalAlignment = HorizontalAlignment.Right; }
                if (fim != null) { fim.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(fim, 3); g.Children.Add(fim); }
                c.Children.Add(g);
            }
        }
    }
}
