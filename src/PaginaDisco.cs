using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace OmniTune
{
    // Escolher a unidade, ver o que ocupa espaço e mandar para a Lixeira o que não serve mais
    public class PaginaDisco
    {
        const int PorVez = 100;
        public readonly FrameworkElement Raiz;
        readonly WrapPanel unidades;
        readonly StackPanel resultado, lista, cabeca;
        readonly TextBlock titulo, resumo, total, nota;
        readonly WrapPanel acoes;
        Button btnEnviar;

        Leitura leitura; PastaLida atual; List<GrupoIgual> grupos; bool parcial;
        string visao = "pastas"; bool maiores = true, protegidos; int limite = PorVez, pedido;
        readonly HashSet<ArquivoLido> marcados = new HashSet<ArquivoLido>();
        readonly Dictionary<ArquivoLido, CheckBox> caixas = new Dictionary<ArquivoLido, CheckBox>();
        bool mexendo;

        public PaginaDisco(Area a)
        {
            StackPanel corpo;
            Raiz = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));
            var c = Kit.Cartao(corpo, "Onde procurar", "Escolha uma unidade ou uma pasta. A análise só lê os tamanhos.");
            unidades = Kit.Add(c, new WrapPanel());
            var l = Kit.Linha(c, 4); l.Margin = new Thickness(0, 4, 0, -8);
            Kit.Botao(l, "Escolher uma pasta", "\uE8B7", EscolherPasta);

            resultado = Kit.Cartao(corpo);
            var quadro = (Border)resultado.Parent; quadro.Visibility = Visibility.Collapsed;
            titulo = Kit.Add(resultado, Kit.Texto("", "Texto", 18, true));
            resumo = Kit.Add(resultado, Kit.Texto("", "TextoSec", 12.5)); resumo.Margin = new Thickness(0, 3, 0, 12);
            Kit.Opcoes(resultado, null, new[] { new[] { "pastas", "Pastas" }, new[] { "arquivos", "Arquivos grandes" }, new[] { "iguais", "Duplicados" } }, visao, v => { visao = v; limite = PorVez; marcados.Clear(); Montar(); });
            cabeca = Kit.Add(resultado, new StackPanel());
            lista = Kit.Add(resultado, new StackPanel { Margin = new Thickness(0, 8, 0, 0) });

            // Usados pelas visões com caixas de marcar
            total = Kit.Texto("", "Texto", 14, true); nota = Kit.Texto("", "TextoSec", 12);
            acoes = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 8, -8, 0) };
            Unidades();
            Raiz.Loaded += (s, e) => Unidades();
        }

        // ---------------------------------------------------------------- escolher
        void Unidades()
        {
            unidades.Children.Clear();
            foreach (var d in Sistema.Discos())
            {
                var letra = d.Letra;
                var b = new Button { Style = Kit.S("BtnCartao"), Width = 212, Margin = new Thickness(0, 0, 10, 10) };
                var sp = new StackPanel { Margin = new Thickness(4, 2, 4, 2) };
                sp.Children.Add(Kit.Texto(letra + " " + (d.DoWindows ? "Windows" : d.Nome), "Texto", 14, true, false));
                var barra = new ProgressBar { Style = Kit.S("Barra"), Value = d.Uso, Margin = new Thickness(0, 9, 0, 7) };
                if (d.Uso >= 92) barra.SetResourceReference(Control.ForegroundProperty, "Vermelho"); else if (d.Uso >= 85) barra.SetResourceReference(Control.ForegroundProperty, "Amarelo");
                sp.Children.Add(barra);
                sp.Children.Add(Kit.Texto(Ui.Tamanho(d.Livre) + " livres de " + Ui.Tamanho(d.Total), "TextoSec", 12));
                b.Content = sp;
                AutomationProperties.SetName(b, "Analisar " + letra);
                b.Click += (s, e) => Analisar(letra + "\\");
                unidades.Children.Add(b);
            }
        }

        void EscolherPasta()
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Escolha a pasta para analisar", ShowNewFolderButton = false })
                if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(d.SelectedPath)) Analisar(d.SelectedPath);
        }

        void Analisar(string caminho)
        {
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar ou cancele"); return; }
            unidades.IsEnabled = false;
            Tarefa.Rodar<Leitura>("Analisando " + caminho, t => Leitura.Ler(t, caminho), l =>
            {
                unidades.IsEnabled = true;
                leitura = l; atual = l.Raiz; grupos = null; limite = PorVez; marcados.Clear();
                ((Border)resultado.Parent).Visibility = Visibility.Visible;
                Montar();
                // Depois do desenho, sobe o resultado para o alto da janela
                Raiz.Dispatcher.BeginInvoke(new Action(() => { var r = (ScrollViewer)Raiz; r.ScrollToVerticalOffset(r.VerticalOffset + ((Border)resultado.Parent).TransformToAncestor(r).Transform(new Point()).Y - 4); }), System.Windows.Threading.DispatcherPriority.Loaded);
            }, e =>
            {
                unidades.IsEnabled = true;
                if (!(e is OperationCanceledException)) Dialogo.Aviso("Não foi possível analisar", e.Message);
            });
        }

        // ---------------------------------------------------------------- montar
        void Montar()
        {
            titulo.Text = leitura.Raiz.Caminho + " tem " + Ui.Tamanho(leitura.Raiz.Tamanho);
            resumo.Text = leitura.Arquivos.ToString("N0") + " arquivos lidos." + (leitura.Negadas == 0 ? "" : " O Windows não deixou abrir " + leitura.Negadas.ToString("N0") + (leitura.Negadas == 1 ? " pasta" : " pastas") + (App.EhAdministrador ? "." : ", porque o OmniTune está sem administrador."));
            cabeca.Children.Clear(); caixas.Clear(); pedido++;
            if (visao == "pastas") Pastas(); else if (visao == "arquivos") Arquivos(); else Iguais();
        }

        void Mais(int tem, int total)
        {
            if (total <= tem) return;
            var l = Kit.Linha(lista, 10);
            Kit.Botao(l, "Mostrar mais (" + (total - tem).ToString("N0") + ")", "\uE70D", () => { limite += PorVez; Montar(); });
        }

        void Vazio(string t) { var x = Kit.Texto(t, "TextoSec", 13); x.Margin = new Thickness(2, 10, 0, 6); lista.Children.Add(x); }

        // ---- pastas
        void Pastas()
        {
            var g = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var sobe = Kit.Botao(null, "Voltar", "\uE72B", () => Entrar(atual.Pai)); sobe.IsEnabled = atual.Pai != null; sobe.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(sobe, Dock.Left); g.Children.Add(sobe);
            var ordem = new StackPanel(); Kit.Opcoes(ordem, null, new[] { new[] { "1", "Maiores" }, new[] { "0", "Menores" } }, maiores ? "1" : "0", v => { maiores = v == "1"; limite = PorVez; Montar(); });
            DockPanel.SetDock(ordem, Dock.Right); g.Children.Add(ordem);
            var onde = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var cam = Kit.Texto(atual.Caminho, "Texto", 13.5, true, false); cam.ToolTip = atual.Caminho; onde.Children.Add(cam);
            onde.Children.Add(Kit.Texto(Ui.Tamanho(atual.Tamanho) + " em " + atual.Arquivos.ToString("N0") + (atual.Arquivos == 1 ? " arquivo" : " arquivos"), "TextoSec", 12));
            g.Children.Add(onde); cabeca.Children.Add(g);

            // Os arquivos soltos são lidos na hora; um HD dormindo demora, então fora da interface
            int este = pedido; var p = atual;
            Tarefa.Rodar<List<ArquivoLido>>(null, t => Leitura.Soltos(p), soltos =>
            {
                if (este != pedido) return;   // já foi para outra pasta
                lista.Children.Clear();
                var tudo = p.Filhas.Select(f => Tuple.Create(f.Tamanho, (object)f)).Concat(soltos.Select(f => Tuple.Create(f.Tamanho, (object)f)));
                var l = (maiores ? tudo.OrderByDescending(x => x.Item1) : tudo.OrderBy(x => x.Item1)).ToList();
                foreach (var x in l.Take(limite)) lista.Children.Add(x.Item2 is PastaLida ? LinhaPasta((PastaLida)x.Item2) : LinhaArquivo((ArquivoLido)x.Item2));
                if (l.Count == 0) Vazio(p.Negada ? "O Windows não deixou abrir esta pasta." : "Esta pasta está vazia.");
                Mais(limite, l.Count);
            }, e => { if (este == pedido) { lista.Children.Clear(); Vazio("Não foi possível ler esta pasta."); } });
        }

        void Entrar(PastaLida p) { if (p == null) return; atual = p; limite = PorVez; Montar(); ((FrameworkElement)cabeca).BringIntoView(); }

        FrameworkElement LinhaPasta(PastaLida p)
        {
            var motivo = Protecao.Motivo(p);
            var det = p.Negada ? "O Windows não deixou abrir" : p.Arquivos.ToString("N0") + (p.Arquivos == 1 ? " arquivo" : " arquivos");
            if (string.Equals(p.Caminho, Locais.Windows, StringComparison.OrdinalIgnoreCase)) det += ". Ocupa menos que isto: o Windows usa alguns arquivos com mais de um nome";
            return Linha("\uE8B7", p.Nome, det, p.Tamanho, motivo, p.Negada ? (Action)null : () => Entrar(p), () => Enviar(p), p.Caminho);
        }
        FrameworkElement LinhaArquivo(ArquivoLido a) { return Linha("\uE8A5", a.Nome, Data(a), a.Tamanho, a.Protegido, null, () => Enviar(new List<ArquivoLido> { a }), a.Caminho); }

        static string Data(ArquivoLido a)
        {
            try { return "Alterado em " + DateTime.FromFileTime(a.Escrito).ToString("dd/MM/yyyy") + (a.Tamanho == 0 && a.Conteudo > 0 ? ", só na nuvem" : ""); } catch (ArgumentOutOfRangeException) { return ""; }
        }

        FrameworkElement Linha(string glifo, string nome, string det, long tam, string motivo, Action entrar, Action enviar, string caminho)
        {
            var g = new Grid { Margin = new Thickness(-6, 0, -6, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
            var m = new Grid();
            foreach (var w in new[] { 30.0, 0, 130, 92 }) m.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            var ic = Ui.Glifo(glifo, 16, null); ic.SetResourceReference(TextBlock.ForegroundProperty, entrar == null ? "TextoSec" : "Destaque"); ic.HorizontalAlignment = HorizontalAlignment.Left; m.Children.Add(ic);
            var t = new StackPanel(); t.Children.Add(Kit.Texto(nome, "Texto", 13, true, false)); if (det != "") t.Children.Add(Kit.Texto(det, "TextoSec", 11.5, false, false));
            Grid.SetColumn(t, 1); m.Children.Add(t);
            double pct = atual.Tamanho > 0 ? 100.0 * tam / atual.Tamanho : 0;
            var b = new ProgressBar { Style = Kit.S("Barra"), Value = pct, Margin = new Thickness(14, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = pct.ToString("0.#") + "% desta pasta" };
            Grid.SetColumn(b, 2); m.Children.Add(b);
            var v = Kit.Texto(Ui.Tamanho(tam), "Texto", 13, true, false); v.TextAlignment = TextAlignment.Right; v.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(v, 3); m.Children.Add(v);
            if (entrar != null)
            {
                var bt = new Button { Style = Kit.S("BtnLinha"), Content = m, ToolTip = "Abrir " + nome }; AutomationProperties.SetName(bt, "Abrir " + nome); bt.Click += (s, e) => entrar(); g.Children.Add(bt);
            }
            else g.Children.Add(new Border { Child = m, Padding = new Thickness(8, 7, 8, 7), ToolTip = caminho });
            var bs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            bs.Children.Add(Icone("\uE838", "Mostrar no Explorer: " + nome, () => Mostrar(caminho)));
            if (motivo == null) bs.Children.Add(Icone("\uE74D", "Enviar para a Lixeira: " + nome, enviar));
            else
            {
                var c = Ui.Glifo("\uE72E", 13, null); c.SetResourceReference(TextBlock.ForegroundProperty, "TextoSec");
                bs.Children.Add(new Border { Width = 34, Height = 32, Margin = new Thickness(4, 0, 0, 0), Background = System.Windows.Media.Brushes.Transparent, Child = c, ToolTip = "Protegido. " + motivo });
            }
            Grid.SetColumn(bs, 1); g.Children.Add(bs);
            return g;
        }

        static Button Icone(string glifo, string nome, Action clique)
        {
            // Glifo em TextBlock: com texto puro no botão, o leitor de tela perderia o "_" do nome
            var b = new Button { Style = Kit.S("BtnIcone"), Content = Ui.Glifo(glifo, 14, null), ToolTip = nome }; AutomationProperties.SetName(b, nome);
            b.Click += (s, e) => { try { clique(); } catch (Exception ex) { App.Log(ex.ToString()); Dialogo.Aviso("Algo deu errado", ex.Message); } };
            return b;
        }
        static void Mostrar(string caminho) { Ui.Abrir("explorer.exe", "/select,\"" + caminho + "\""); }

        // ---- barra com o total marcado
        void BarraDeMarcados(string explica, params Button[] extras)
        {
            var g = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Soltar(total); Soltar(nota); Soltar(acoes);
            nota.Text = explica; sp.Children.Add(total); sp.Children.Add(nota); g.Children.Add(sp);
            acoes.Children.Clear(); foreach (var b in extras) acoes.Children.Add(b);
            btnEnviar = Kit.Botao(acoes, "Enviar para a Lixeira", "\uE74D", () => { if (visao == "iguais") EnviarIguais(); else Enviar(marcados.ToList()); }, "BtnDestaque");
            Grid.SetColumn(acoes, 1); g.Children.Add(acoes);
            cabeca.Children.Add(g); Somar();
        }
        static void Soltar(FrameworkElement e) { var p = e.Parent as Panel; if (p != null) p.Children.Remove(e); }
        void Somar()
        {
            int n = marcados.Count; btnEnviar.IsEnabled = n > 0;
            total.Text = n == 0 ? "Nada marcado" : n.ToString("N0") + (n == 1 ? " arquivo marcado, " : " arquivos marcados, ") + Ui.Tamanho(marcados.Sum(a => (double)a.Tamanho));
        }

        FrameworkElement LinhaMarcavel(ArquivoLido a, bool comPasta, string selo, Func<ArquivoLido, bool> podeMarcar)
        {
            var g = new Grid { Margin = new Thickness(-8, 0, -6, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            var m = new Grid(); m.ColumnDefinitions.Add(new ColumnDefinition()); m.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel();
            var cima = new DockPanel { LastChildFill = false };
            cima.Children.Add(Kit.Texto(comPasta ? a.Nome : a.Pasta.Caminho, "Texto", 13, true, false)); if (selo != null) cima.Children.Add(Kit.Selo(selo, "Verde"));
            sp.Children.Add(cima);
            sp.Children.Add(Kit.Texto(a.Protegido ?? (comPasta ? a.Pasta.Caminho + "   " : a.Nome + "   ") + Data(a), "TextoSec", 11.5, false, false));
            m.Children.Add(sp);
            var v = Kit.Texto(Ui.Tamanho(a.Tamanho), "Texto", 13, true, false); v.Margin = new Thickness(14, 0, 4, 0); v.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(v, 1); m.Children.Add(v);
            var c = new CheckBox { Style = Kit.S("Marcavel"), Content = m, IsEnabled = a.Protegido == null, IsChecked = marcados.Contains(a), ToolTip = a.Caminho };
            AutomationProperties.SetName(c, a.Caminho);
            c.Checked += (s, e) =>
            {
                if (mexendo) return;
                if (podeMarcar != null && !podeMarcar(a)) { mexendo = true; c.IsChecked = false; mexendo = false; Principal.Atual.Avisar("Pelo menos uma cópia precisa ficar"); return; }
                marcados.Add(a); Somar();
            };
            c.Unchecked += (s, e) => { if (mexendo) return; marcados.Remove(a); Somar(); };
            caixas[a] = c; g.Children.Add(c);
            var x = Icone("\uE838", "Mostrar no Explorer: " + a.Caminho, () => Mostrar(a.Caminho)); Grid.SetColumn(x, 1); g.Children.Add(x);
            return g;
        }

        // ---- arquivos grandes
        void Arquivos()
        {
            lista.Children.Clear();
            var l = leitura.Grandes.Where(a => protegidos || a.Protegido == null).ToList();
            BarraDeMarcados("Confira antes: o OmniTune não sabe o que é importante para você.");
            Kit.Interruptor(cabeca, "Mostrar também os protegidos", protegidos, "Arquivos do Windows, de programas e de jogos. Aparecem só para consulta.", v => { protegidos = v; limite = PorVez; Montar(); });
            foreach (var a in l.Take(limite)) lista.Children.Add(LinhaMarcavel(a, true, null, null));
            if (l.Count == 0) Vazio("Nenhum arquivo com mais de 1 MB.");
            Mais(limite, l.Count);
        }

        // ---- duplicados
        void Iguais()
        {
            lista.Children.Clear();
            if (grupos == null)
            {
                Vazio("Compara o conteúdo dos arquivos com mais de 1 MB e mostra os que são idênticos. Programas, jogos e o Windows ficam de fora, porque repetem arquivos de propósito. Em um HD cheio, pode levar vários minutos.");
                var b = Kit.Linha(lista, 10); Kit.Botao(b, "Procurar duplicados", "\uE721", Procurar, "BtnDestaque");
                return;
            }
            if (grupos.Count == 0) { Vazio(parcial ? "A busca foi cancelada antes de achar algum duplicado." : "Nenhum arquivo duplicado."); var b = Kit.Linha(lista, 10); Kit.Botao(b, "Procurar de novo", "\uE72C", Procurar); return; }
            BarraDeMarcados((parcial ? "Busca cancelada: só o que deu tempo de conferir. " : "") + Ui.Tamanho(grupos.Sum(g => (double)g.Sobra)) + " em cópias. Uma de cada sempre fica.",
                Kit.Botao(null, "Marcar as mais novas", "\uE73A", MarcarNovas));
            foreach (var g in grupos.Take(limite))
            {
                var grupo = g;
                var t = Kit.Texto(g.Copias.Count + " cópias de " + Ui.Tamanho(g.Tamanho), "TextoSec", 12, true); t.Margin = new Thickness(2, 14, 0, 2); lista.Children.Add(t);
                foreach (var a in g.Copias) lista.Children.Add(LinhaMarcavel(a, false, a == g.Copias[0] ? "Mais antiga" : null, x => grupo.Copias.Any(y => y != x && !marcados.Contains(y))));
            }
            Mais(limite, grupos.Count);
        }

        // Só os grupos que estão na tela: ninguém deve mandar embora o que não viu
        void MarcarNovas()
        {
            foreach (var g in grupos.Take(limite)) { caixas[g.Copias[0]].IsChecked = false; foreach (var a in g.Copias.Skip(1)) caixas[a].IsChecked = true; }
        }

        void Procurar()
        {
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar ou cancele"); return; }
            var l = leitura; bool parou = false;
            lista.IsEnabled = false;
            Tarefa.Rodar<List<GrupoIgual>>("Procurando duplicados", t => { var r = l.Iguais(t); parou = t.Cancelada; return r; }, r =>
            {
                lista.IsEnabled = true; if (l != leitura) return;
                grupos = r; parcial = parou; marcados.Clear(); limite = PorVez; if (visao == "iguais") Montar();
            }, e => { lista.IsEnabled = true; Dialogo.Aviso("Não foi possível comparar", e.Message); });
        }

        // ---------------------------------------------------------------- enviar para a Lixeira
        static bool Confirmar(string tit, IEnumerable<string> nomes, int n)
        {
            var txt = string.Join("\n", nomes.Take(6)) + (n > 6 ? "\ne mais " + (n - 6).ToString("N0") : "");
            return Dialogo.Mostrar(tit, txt + "\n\nDá para restaurar pela Lixeira. O espaço só volta quando ela for esvaziada." + (App.Simular ? "\n\nSimulação: nada será movido." : ""), "perigo", "Enviar", "Cancelar");
        }

        void Enviar(PastaLida p)
        {
            if (!Confirmar("Enviar a pasta para a Lixeira?", new[] { p.Caminho, Ui.Tamanho(p.Tamanho) + " em " + p.Arquivos.ToString("N0") + " arquivos" }, 2)) return;
            Mover(new List<Pedido> { new Pedido { Caminho = p.Caminho, Pasta = p, Tamanho = p.Tamanho } });
        }
        void Enviar(List<ArquivoLido> l)
        {
            if (l.Count == 0 || !Confirmar(l.Count == 1 ? "Enviar o arquivo para a Lixeira?" : "Enviar " + l.Count.ToString("N0") + " arquivos para a Lixeira?", l.OrderByDescending(a => a.Tamanho).Select(a => a.Caminho), l.Count)) return;
            Mover(l.Select(a => new Pedido { Caminho = a.Caminho, Arquivo = a, Tamanho = a.Tamanho }).ToList());
        }
        void EnviarIguais()
        {
            var l = marcados.ToList(); var sai = new HashSet<ArquivoLido>(l);
            if (l.Count == 0 || !Confirmar(l.Count == 1 ? "Enviar a cópia para a Lixeira?" : "Enviar " + l.Count.ToString("N0") + " cópias para a Lixeira?", l.OrderByDescending(a => a.Tamanho).Select(a => a.Caminho), l.Count)) return;
            var de = grupos.SelectMany(g => g.Copias.Select(c => Tuple.Create(c, g))).ToDictionary(x => x.Item1, x => x.Item2);
            Mover(l.Select(a => new Pedido { Caminho = a.Caminho, Arquivo = a, Tamanho = a.Tamanho, Conferir = () => Leitura.PorQueNao(de[a], a, sai) }).ToList());
        }

        class Pedido { public string Caminho, Erro; public PastaLida Pasta; public ArquivoLido Arquivo; public long Tamanho; public Func<string> Conferir; public bool Feito; }

        void Mover(List<Pedido> l)
        {
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar"); return; }
            resultado.IsEnabled = unidades.IsEnabled = false;
            Tarefa.Rodar<bool>(App.Simular ? "Simulando o envio para a Lixeira" : "Enviando para a Lixeira", t =>
            {
                int n = 0;
                foreach (var p in l)
                {
                    if (t.Cancelada) break;   // o que já foi fica na Lixeira; a tela mostra quanto
                    t.Progresso(100.0 * n++ / l.Count, p.Caminho);
                    string onde;
                    // Um item com erro não pode parar os outros, nem esconder o que já foi
                    try
                    {
                        p.Erro = p.Conferir == null ? null : p.Conferir();
                        if (p.Erro == null) p.Erro = p.Pasta != null ? Protecao.Motivo(p.Pasta) : null;
                        if (p.Erro == null) p.Erro = Lixeira.Enviar(p.Caminho, p.Pasta != null, out onde);
                    }
                    catch (Exception ex) { p.Erro = ex.Message; }
                    p.Feito = p.Erro == null;
                    App.Log((p.Feito ? App.Simular ? "Iria para a Lixeira: " : "Foi para a Lixeira: " : "Ficou, " + p.Erro + ": ") + p.Caminho);
                }
                var ok = l.Where(p => p.Feito).ToList();
                if (ok.Count > 0 && !App.Simular) Historico.Registrar("Disco", ok.Count == 1 ? "Enviado para a Lixeira" : ok.Count.ToString("N0") + " itens enviados para a Lixeira", Ui.Tamanho(ok.Sum(p => (double)p.Tamanho)) + ": " + string.Join(", ", ok.Take(5).Select(p => p.Caminho)) + (ok.Count > 5 ? " e mais " + (ok.Count - 5) : ""));
                return true;
            }, r => Fim(l), e => { resultado.IsEnabled = unidades.IsEnabled = true; Dialogo.Aviso("O envio parou", e.Message); });
        }

        void Fim(List<Pedido> l)
        {
            resultado.IsEnabled = unidades.IsEnabled = true;
            var ok = l.Where(p => p.Feito).ToList(); var falhou = l.Where(p => p.Erro != null).ToList();
            if (!App.Simular)
                foreach (var p in ok)
                {
                    if (p.Pasta != null) leitura.Esquecer(p.Pasta); else leitura.Esquecer(p.Arquivo);
                    if (grupos != null) foreach (var g in grupos) g.Copias.RemoveAll(c => string.Equals(c.Caminho, p.Caminho, StringComparison.OrdinalIgnoreCase) || (p.Pasta != null && Protecao.Dentro(c.Caminho, p.Caminho)));
                }
            if (grupos != null) grupos.RemoveAll(g => g.Copias.Count < 2);
            marcados.Clear(); Montar();
            var tam = Ui.Tamanho(ok.Sum(p => (double)p.Tamanho)); var itens = ok.Count == 1 ? "1 item" : ok.Count.ToString("N0") + " itens";
            var txt = ok.Count == 0 ? "Nada foi movido." : App.Simular ? "Simulação: " + itens + " (" + tam + ") " + (ok.Count == 1 ? "iria" : "iriam") + " para a Lixeira. Nada foi movido." : itens + " (" + tam + ") na Lixeira. O espaço volta quando você esvaziar a Lixeira.";
            if (falhou.Count > 0) txt += "\n\nFicaram no lugar:\n" + string.Join("\n", falhou.Take(6).Select(p => p.Caminho + ": " + p.Erro)) + (falhou.Count > 6 ? "\ne mais " + (falhou.Count - 6) : "");
            if (ok.Count == 0 || App.Simular) Dialogo.Mostrar(ok.Count == 0 ? "Não foi possível enviar" : "Simulação", txt, ok.Count == 0 ? "aviso" : "info");
            else if (Dialogo.Mostrar("Enviado para a Lixeira", txt, falhou.Count > 0 ? "aviso" : "ok", "Abrir a Lixeira", "Fechar")) Ui.Abrir("explorer.exe", "shell:RecycleBinFolder");
        }
    }
}
