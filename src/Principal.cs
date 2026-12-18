using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace OmniTune
{
    // Uma área do menu lateral. A tela só é montada na primeira vez que a pessoa entra nela.
    public class Area
    {
        public readonly string Id, Nome, Glifo, Cor, Sub;
        readonly Func<Area, FrameworkElement> criar;
        FrameworkElement tela;
        public RadioButton Botao;

        public Area(string id, string nome, string glifo, string cor, string sub, Func<Area, FrameworkElement> criar)
        { Id = id; Nome = nome; Glifo = glifo; Cor = cor; Sub = sub; this.criar = criar; }

        public FrameworkElement Tela { get { return tela ?? (tela = criar(this)); } }
    }

    // Janela principal: menu lateral, palco das páginas e barra de situação
    public class Principal
    {
        public static Principal Atual;
        public readonly Window Janela;
        readonly Grid raiz, palco;
        readonly Button btnMax, btnCancelar;
        readonly TextBlock icoStatus, lblStatus;
        readonly ProgressBar barra;
        readonly RotateTransform giro;
        readonly List<Area> areas;
        bool girando, saindo;

        public Principal()
        {
            Atual = this;
            Janela = Ui.Carregar<Window>("Principal.xaml");
            Janela.Icon = Ui.Logo;
            raiz = Ui.Achar<Grid>(Janela, "raiz");
            palco = Ui.Achar<Grid>(Janela, "palco");
            btnMax = Ui.Achar<Button>(Janela, "btnMax");
            btnCancelar = Ui.Achar<Button>(Janela, "btnCancelar");
            icoStatus = Ui.Achar<TextBlock>(Janela, "icoStatus");
            lblStatus = Ui.Achar<TextBlock>(Janela, "lblStatus");
            barra = Ui.Achar<ProgressBar>(Janela, "barraTarefa");
            giro = Ui.Achar<RotateTransform>(Janela, "giro");
            Ui.Achar<Image>(Janela, "imgLogo").Source = Ui.Logo;
            Ui.Achar<TextBlock>(Janela, "lblVersao").Text = "OmniTune " + App.Versao;
            Dialogo.Ligar(Janela);

            LigarBarraDeTitulo();
            MostrarSistema();
            if (App.Simular)
            {
                Janela.Title = "OmniTune (simulação)";
                Ui.Achar<Border>(Janela, "faixaSimular").Visibility = Visibility.Visible;
            }

            areas = Paginas.Todas();
            var menu = Ui.Achar<StackPanel>(Janela, "menu");
            foreach (var a in areas)
            {
                var area = a;
                area.Botao = new RadioButton { Style = Kit.S("Nav"), Tag = area.Glifo, Content = area.Nome };
                area.Botao.Checked += (s, e) => Entrar(area);
                menu.Children.Add(area.Botao);
            }
            var inicial = Config.Atual.AbrirNaUltima ? areas.FirstOrDefault(x => x.Id == Config.Atual.UltimaPagina) : null;
            (inicial ?? areas[0]).Botao.IsChecked = true;

            btnCancelar.Click += (s, e) => { if (Tarefa.Atual != null) Tarefa.Atual.Cancelar(); };
            Tarefa.Mudou += AtualizarBarra;
            Janela.Closing += AoFechar;
            Tema.RegistrarJanela(Janela);
            ModoJogo.PrepararAtalho(Janela);
        }

        void LigarBarraDeTitulo()
        {
            Ui.Achar<Button>(Janela, "btnMin").Click += (s, e) => Janela.WindowState = WindowState.Minimized;
            btnMax.Click += (s, e) => Janela.WindowState = Janela.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            Ui.Achar<Button>(Janela, "btnFechar").Click += (s, e) => Janela.Close();
            Janela.StateChanged += (s, e) =>
            {
                bool max = Janela.WindowState == WindowState.Maximized;
                // Maximizada, o Windows empurra as bordas para fora da tela: compensa para nada ficar cortado
                raiz.Margin = new Thickness(max ? 7 : 0);
                btnMax.Content = max ? "\uE923" : "\uE922";
                btnMax.ToolTip = max ? "Restaurar" : "Maximizar";
            };
        }

        void MostrarSistema()
        {
            Ui.Achar<TextBlock>(Janela, "lblWindows").Text = App.NomeWindows;
            Ui.Achar<TextBlock>(Janela, "lblWindowsDet").Text = App.DetalheWindows;
            bool adm = App.EhAdministrador;
            string cor = adm ? "Verde" : "Amarelo";
            Ui.Achar<Border>(Janela, "seloAdmin").SetResourceReference(Border.BackgroundProperty, cor + "Suave");
            var ic = Ui.Achar<TextBlock>(Janela, "seloAdminIcone");
            ic.Text = adm ? "\uE83D" : "\uE7BA";
            ic.SetResourceReference(TextBlock.ForegroundProperty, cor);
            var tx = Ui.Achar<TextBlock>(Janela, "seloAdminTexto");
            tx.Text = adm ? "Administrador" : "Sem administrador";
            tx.SetResourceReference(TextBlock.ForegroundProperty, cor);
        }

        void Entrar(Area a)
        {
            var tela = a.Tela;
            palco.Children.Clear();
            palco.Children.Add(tela);
            if (Config.Atual.UltimaPagina != a.Id)
            {
                Config.Atual.UltimaPagina = a.Id;
                if (Config.Atual.AbrirNaUltima) Config.Salvar();
            }
            // Respeita quem desligou as animações no Windows
            if (!SystemParameters.ClientAreaAnimation) { tela.Opacity = 1; return; }
            var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
            var mov = new TranslateTransform();
            tela.RenderTransform = mov;
            tela.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            mov.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = suave });
        }

        public void Ir(string id) { areas.First(x => x.Id == id).Botao.IsChecked = true; }

        // Recado curto na barra de baixo; some quando outra tarefa começa
        public void Avisar(string texto) { if (Tarefa.Atual == null) lblStatus.Text = texto; }

        void AtualizarBarra()
        {
            var t = Tarefa.Atual;
            bool ocupado = t != null;
            lblStatus.Text = ocupado ? t.Texto : "Pronto";
            icoStatus.Text = ocupado ? "\uE72C" : "\uE73E";
            icoStatus.SetResourceReference(TextBlock.ForegroundProperty, ocupado ? "Destaque" : "Verde");
            barra.Visibility = ocupado && t.Porcento >= 0 ? Visibility.Visible : Visibility.Collapsed;
            barra.Value = ocupado ? Math.Max(0, t.Porcento) : 0;
            btnCancelar.Visibility = ocupado ? Visibility.Visible : Visibility.Collapsed;
            btnCancelar.IsEnabled = ocupado && !t.Cancelada;
            if (ocupado == girando) return;
            girando = ocupado;
            giro.BeginAnimation(RotateTransform.AngleProperty, !ocupado ? null :
                new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
        }

        void AoFechar(object s, System.ComponentModel.CancelEventArgs e)
        {
            // Com um diálogo aberto, fechar a janela vale como "não"
            if (Dialogo.Aberto) { e.Cancel = true; Dialogo.Fechar(false); return; }
            if (Tarefa.Atual == null)
            {
                if (App.Simular || saindo || !ModoJogo.Ativo) return;
                e.Cancel = true;
                Janela.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Dialogo.Mostrar("O Modo jogo está ligado", "Quer voltar tudo ao normal antes de sair? Se deixar ligado, dá para desligar quando abrir o OmniTune de novo.", "aviso", "Voltar ao normal", "Sair assim mesmo")) { ModoJogo.Alternar(); return; }
                    saindo = true;
                    Janela.Close();
                }));
                return;
            }
            // A pergunta não pode rodar dentro do próprio evento de fechar
            e.Cancel = true;
            Janela.Dispatcher.BeginInvoke(new Action(() =>
            {
                var t = Tarefa.Atual;
                if (t != null && !Dialogo.Mostrar("Ainda estou trabalhando", t.Titulo + " ainda não terminou. Quer cancelar?", "aviso", "Cancelar a tarefa", "Continuar")) return;
                if (Tarefa.Atual != null) Tarefa.Atual.Cancelar();
            }));
        }

        public void TrazerParaFrente()
        {
            if (Janela.WindowState == WindowState.Minimized) Janela.WindowState = WindowState.Normal;
            Janela.Activate();
            // O Windows às vezes só pisca o ícone; passar por "sempre no topo" garante que a janela apareça
            Janela.Topmost = true; Janela.Topmost = false;
        }
    }
}
