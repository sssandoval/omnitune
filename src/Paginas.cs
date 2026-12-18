using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OmniTune
{
    public static class Paginas
    {
        public static List<Area> Todas()
        {
            return new List<Area>
            {
                new Area("inicio", "Início", "\uE80F", "#8B7CFF", "Resumo do PC e atalhos do dia a dia", a => EmBreve(a, 1,
                    "Resumo do PC: Windows, processador, memória, placa de vídeo e discos",
                    "Uso de processador e memória ao vivo",
                    "Nota de saúde e atalhos: Limpeza rápida, Liberar RAM e Modo jogo")),
                new Area("limpeza", "Limpeza", "\uEA99", "#2DB5A0", "Libere espaço apagando só o que o Windows e os programas recriam", a => EmBreve(a, 1,
                    "Três passos: analisar, revisar item por item e só então limpar",
                    "Temporários, cache dos navegadores, cache de shader da GPU e do Windows Update",
                    "Senhas, histórico, cookies e favoritos nunca são tocados")),
                new Area("desempenho", "Desempenho", "\uEC4A", "#F08A3C", "Ajustes do Windows com explicação e botão de desfazer", a => EmBreve(a, 2,
                    "Plano de energia, efeitos visuais, apps em segundo plano e serviços",
                    "Cada ajuste mostra o que faz, o ganho esperado e o risco",
                    "O valor anterior fica guardado para desfazer quando quiser")),
                new Area("inicializacao", "Inicialização", "\uE7E8", "#4C9BFF", "Escolha o que abre junto com o Windows", a => EmBreve(a, 2,
                    "Lista de tudo que abre com o Windows, com o impacto estimado",
                    "Ativar e desativar como no Gerenciador de Tarefas, sem apagar nada")),
                new Area("jogos", "Jogos", "\uE7FC", "#E0558F", "Deixe o PC livre para o jogo e volte tudo ao normal depois", a => EmBreve(a, 2,
                    "Modo jogo em um clique: plano de energia, memória e programas que você escolher",
                    "Ao desativar, tudo volta como estava")),
                new Area("disco", "Disco", "\uEDA2", "#3FA7D6", "Descubra o que está ocupando espaço", a => EmBreve(a, 1,
                    "Maiores pastas e arquivos, por unidade",
                    "Arquivos grandes e duplicados, sempre mandando para a Lixeira")),
                new Area("reparos", "Reparos", "\uE90F", "#C7902B", "Conserte problemas comuns do Windows", a => EmBreve(a, 3,
                    "Verificar e reparar arquivos do Windows",
                    "Reparo de rede, impressão, ícones e miniaturas",
                    "Verificação de disco agendada")),
                new Area("diagnostico", "Diagnóstico", "\uE9D9", "#37A86B", "Veja a saúde do PC em um painel no navegador", a => EmBreve(a, 4,
                    "Painel no navegador, só neste PC, sem enviar nada para a internet",
                    "Discos, erros recentes, drivers, segurança e rede, com o que fazer em cada caso",
                    "Relatório em um arquivo só, para abrir em qualquer lugar")),
                new Area("historico", "Histórico", "\uE81C", "#7A88A8", "Tudo o que o OmniTune mudou neste PC", Historico),
                new Area("ajustes", "Ajustes", "\uE713", "#6E7BF2", "Aparência e preferências do OmniTune", a => new PaginaAjustes(a).Raiz)
            };
        }

        static FrameworkElement EmBreve(Area a, int fase, params string[] itens)
        {
            StackPanel corpo;
            var sv = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));
            var c = Kit.Cartao(corpo, "Em breve", "Esta área chega na fase " + fase + " do OmniTune. O que ela vai ter:");
            foreach (var i in itens)
            {
                var g = new Grid { Margin = new Thickness(2, 5, 0, 5) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var ic = Ui.Glifo("\uE915", 12, null);
                ic.HorizontalAlignment = HorizontalAlignment.Left;
                ic.SetResourceReference(TextBlock.ForegroundProperty, "Destaque");
                g.Children.Add(ic);
                var t = Kit.Texto(i, "Texto", 13.5);
                Grid.SetColumn(t, 1);
                g.Children.Add(t);
                c.Children.Add(g);
            }
            return sv;
        }

        static FrameworkElement Historico(Area a)
        {
            StackPanel corpo;
            var sv = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));
            var c = Kit.Cartao(corpo);
            c.Children.Add(Kit.Texto("Nenhuma mudança feita até agora", "Texto", 15, true));
            var d = Kit.Texto("Quando um ajuste for aplicado, ele aparece aqui com a data, o valor anterior e o botão Desfazer.", "TextoSec");
            d.Margin = new Thickness(0, 4, 0, 0);
            c.Children.Add(d);
            return sv;
        }
    }

    // ---------------------------------------------------------------- Ajustes (aparência, preferências e sobre)
    public class PaginaAjustes
    {
        public readonly FrameworkElement Raiz;
        readonly StackPanel aparencia;
        bool remontar;

        static readonly string[] cores = { "#8B7CFF", "#B6F23A", "#0A84FF", "#2DD4BF", "#3DD6A3", "#FFB547", "#FF7A59", "#F472B6" };

        public PaginaAjustes(Area a)
        {
            StackPanel corpo;
            var sv = Kit.Rolagem(out corpo);
            Raiz = sv;
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));

            aparencia = Kit.Cartao(corpo);
            MontarAparencia();
            // O tema pode mudar sozinho (automático): remonta depois, porque a mudança pode vir de um botão daqui mesmo
            Tema.Mudou += () =>
            {
                if (remontar) return;
                remontar = true;
                sv.Dispatcher.BeginInvoke(new Action(() => { remontar = false; MontarAparencia(); }));
            };

            var pref = Kit.Cartao(corpo, "Preferências");
            Kit.Interruptor(pref, "Abrir na última área usada", Config.Atual.AbrirNaUltima, "Desligado, o OmniTune sempre abre no Início.", v => { Config.Atual.AbrirNaUltima = v; Config.Salvar(); });

            var sobre = Kit.Cartao(corpo, "Sobre");
            Kit.Par(sobre, "Versão", App.Versao + (App.Simular ? " (simulação)" : ""));
            Kit.Par(sobre, "Animações", App.Hz + " quadros por segundo, na taxa do monitor");
            Kit.Par(sobre, "Pasta de dados", App.PastaDados);
            var logs = Kit.Par(sobre, "Registros", "Calculando...");
            Tarefa.Rodar<string>(null, t => ResumoLogs(), r => logs.Text = r, e => logs.Text = "Não foi possível ler");
            var l = Kit.Linha(sobre, 12);
            Kit.Botao(l, "Abrir pasta de dados", "\uE8B7", () => { Directory.CreateDirectory(App.PastaDados); Ui.Abrir("explorer.exe", "\"" + App.PastaDados + "\""); });
            Kit.Botao(l, "Ver registro de hoje", "\uE8A5", () => Ui.Abrir("notepad.exe", "\"" + App.ArquivoLog + "\""));
            Kit.Botao(l, "Página no GitHub", "\uE774", () => Ui.Abrir(App.Repositorio));
        }

        static string ResumoLogs()
        {
            var fs = new DirectoryInfo(App.PastaLogs).GetFiles("*.log");
            return fs.Length + (fs.Length == 1 ? " arquivo, " : " arquivos, ") + Ui.Tamanho(fs.Sum(f => (double)f.Length)) + " (guardados por 30 dias)";
        }

        void MontarAparencia()
        {
            aparencia.Children.Clear();
            aparencia.Children.Add(new TextBlock { Text = "APARÊNCIA", Style = Kit.S("Secao") });

            var wp = new WrapPanel();
            aparencia.Children.Add(wp);
            foreach (var p in Tema.Prontos) wp.Children.Add(Amostra(p));

            Kit.Rotulo(aparencia, "Cor de destaque");
            var linha = new WrapPanel();
            aparencia.Children.Add(linha);
            foreach (var c in cores)
            {
                var cor = c;
                bool atual = string.Equals(cor, Tema.Atual.Destaque, StringComparison.OrdinalIgnoreCase);
                var b = new Button { Style = Kit.S("BtnCartao"), Width = 40, Height = 40, Margin = new Thickness(0, 0, 8, 8), ToolTip = cor };
                System.Windows.Automation.AutomationProperties.SetName(b, "Cor " + cor);
                b.Content = new Border { Background = Ui.Pincel(cor), CornerRadius = new CornerRadius(6) };
                if (atual) b.SetResourceReference(Control.BorderBrushProperty, "Texto");
                b.Click += (s, e) => { Tema.Atual.Destaque = cor; Personalizado(); };
                linha.Children.Add(b);
            }

            Kit.Opcoes(aparencia, "Fundo", new[] { new[] { "solido", "Sólido" }, new[] { "vidro", "Translúcido" } }, Tema.Atual.Modo, v =>
            {
                Tema.Atual.Modo = v;
                if (v == "vidro" && Tema.Atual.Opacidade > 90) Tema.Atual.Opacidade = 85;
                Personalizado();
            });
            if (Tema.Atual.Modo == "vidro")
            {
                int o = Tema.Atual.Opacidade;
                Kit.Opcoes(aparencia, "Transparência", new[] { new[] { "85", "Leve" }, new[] { "72", "Média" }, new[] { "55", "Forte" } },
                    o >= 79 ? "85" : o >= 64 ? "72" : "55", v => { Tema.Atual.Opacidade = int.Parse(v); Personalizado(); });
            }
            Kit.Opcoes(aparencia, "Trocar entre claro e escuro", new[] { new[] { "", "Não trocar" }, new[] { "windows", "Seguir o Windows" }, new[] { "horario", "Claro das 7h às 18h30" } },
                Tema.Atual.AutoTema, v => { Tema.Atual.AutoTema = v; Tema.SalvarDepois(); Tema.VerificarAuto(true); });
        }

        static void Personalizado() { Tema.Atual.TemaPronto = ""; Tema.Aplicar(); Tema.SalvarDepois(); }

        static Button Amostra(TemaPronto p)
        {
            var b = new Button { Style = Kit.S("BtnCartao"), Width = 150, Margin = new Thickness(0, 0, 10, 10), ToolTip = p.Desc };
            System.Windows.Automation.AutomationProperties.SetName(b, "Tema " + p.Nome);
            if (p.Nome == Tema.Atual.TemaPronto) b.SetResourceReference(Control.BorderBrushProperty, "Destaque");
            var sp = new StackPanel();
            var tela = new Grid { Height = 48 };
            tela.Children.Add(new Border { Background = Ui.Pincel(p.Fundo), BorderBrush = Ui.Pincel(Ui.ComAlfa(Ui.Cor(p.TextoSec), 0.4)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7) });
            var riscos = new StackPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            riscos.Children.Add(Risco(p.Texto, 62));
            riscos.Children.Add(Risco(p.TextoSec, 44));
            riscos.Children.Add(Risco(p.Destaque, 28));
            tela.Children.Add(riscos);
            sp.Children.Add(tela);
            var t = Kit.Texto(p.Nome, "Texto", 12, true, false);
            t.Margin = new Thickness(1, 8, 0, 0);
            sp.Children.Add(t);
            b.Content = sp;
            b.Click += (s, e) => Tema.AplicarPronto(p, true);
            return b;
        }

        static Border Risco(string cor, double largura)
        {
            return new Border { Background = Ui.Pincel(cor), Width = largura, Height = 5, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 2) };
        }
    }
}
