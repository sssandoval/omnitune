using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OmniAdmin
{
    public class ItemDisco
    {
        public string Tipo { get; set; }   // pasta | arquivo | tipo
        public string Nome { get; set; }
        public string Caminho { get; set; }
        public long Tamanho { get; set; }
        public string TamanhoTexto { get; set; }
        public double Pct { get; set; }
        public string PctTexto { get; set; }
        public string Info { get; set; }
        public double InfoOrdem { get; set; }
        public DateTime Data { get; set; }
        public string DataTexto { get; set; }
        public DirNode No { get; set; }
        public string Icone { get; set; }
        public Brush CorIcone { get; set; }
    }

    // Espaço em disco (portado do OmniTune) — local ou \\PC\C$
    public class PaginaDisco : IPagina
    {
        public FrameworkElement Raiz { get; private set; }
        readonly WrapPanel painelDrives;
        readonly TextBox txtCaminho;
        readonly Border boxVarredura, boxResultados, boxInicio;
        readonly TextBlock lblVarTitulo, lblVarPct, lblVarDetalhe, lblVarAtual, lblPasta, lblResumo, lblVazio;
        readonly ProgressBar barVar;
        readonly Button btnParar, btnSubir, btnAnalisar, btnProcurar;
        readonly RadioButton rbPastas, rbArquivos, rbTipos, rbMaior, rbMenor;
        readonly ListView lista;
        readonly GridViewColumnHeader colNome, colTamanho, colInfo, colData;
        readonly DispatcherTimer timer;
        DiskScanner scan;
        long usadoEsperado;
        DirNode noAtual;
        string campo = "Tamanho"; bool desc = true; bool ignorarOrdem;
        bool cancelado;

        static readonly Brush corPasta = Ui.Pincel("#FFC857"), corArquivo = Ui.Pincel("#8C93AA"), corTipo = Ui.Pincel("#A78BFA"),
            corNegado = Ui.Pincel("#FF6B7A"), corVideo = Ui.Pincel("#FF8FB1"), corImagem = Ui.Pincel("#5CC8FF"), corAudio = Ui.Pincel("#3DD6A3"), corPacote = Ui.Pincel("#FFB547");
        static readonly HashSet<string> extVideo = new HashSet<string> { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".ts" };
        static readonly HashSet<string> extImagem = new HashSet<string> { ".jpg", ".jpeg", ".png", ".gif", ".heic", ".bmp", ".webp", ".psd", ".raw", ".cr2", ".nef" };
        static readonly HashSet<string> extAudio = new HashSet<string> { ".mp3", ".flac", ".wav", ".m4a", ".ogg", ".aac" };
        static readonly HashSet<string> extPacote = new HashSet<string> { ".zip", ".rar", ".7z", ".gz", ".tar", ".iso", ".img", ".vhdx", ".vhd", ".vmdk", ".vdi", ".exe", ".msi", ".msix", ".cab", ".esd", ".wim" };
        static readonly Dictionary<string, string> tipos = new Dictionary<string, string> {
            {".mp4","vídeo"},{".mkv","vídeo"},{".avi","vídeo"},{".mov","vídeo"},{".wmv","vídeo"},{".jpg","imagem"},{".jpeg","imagem"},{".png","imagem"},{".gif","imagem"},{".heic","imagem"},
            {".psd","imagem do Photoshop"},{".mp3","música"},{".flac","música"},{".wav","áudio"},{".zip","compactado"},{".rar","compactado"},{".7z","compactado"},
            {".iso","imagem de disco"},{".vhdx","disco virtual"},{".vhd","disco virtual"},{".vmdk","disco virtual"},{".exe","programa ou instalador"},{".msi","instalador"},
            {".dll","biblioteca de programa"},{".sys","arquivo do sistema"},{".pak","dados de jogo"},{".cab","pacote do Windows"},{".esd","imagem do Windows"},{".wim","imagem do Windows"},
            {".log","registro (log)"},{".etl","rastreamento do Windows"},{".tmp","temporário"},{".dmp","despejo de memória"},{".pdf","PDF"},{".docx","Word"},{".xlsx","Excel"},{".pptx","PowerPoint"},
            {".db","banco de dados"},{".mdf","banco de dados"},{".ldf","log de banco de dados"},{".ost","Outlook (offline)"},{".pst","Outlook"},{".bin","dados binários"},{".dat","dados"} };

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetDiskFreeSpaceEx(string pasta, out ulong livreUsuario, out ulong total, out ulong livreTotal);

        public PaginaDisco()
        {
            Raiz = Ui.Carregar<FrameworkElement>("PaginaDisco.xaml");
            painelDrives = Ui.Achar<WrapPanel>(Raiz, "painelDrives");
            txtCaminho = Ui.Achar<TextBox>(Raiz, "txtCaminho");
            boxVarredura = Ui.Achar<Border>(Raiz, "boxVarredura");
            boxResultados = Ui.Achar<Border>(Raiz, "boxResultados");
            boxInicio = Ui.Achar<Border>(Raiz, "boxInicio");
            lblVarTitulo = Ui.Achar<TextBlock>(Raiz, "lblVarTitulo");
            lblVarPct = Ui.Achar<TextBlock>(Raiz, "lblVarPct");
            lblVarDetalhe = Ui.Achar<TextBlock>(Raiz, "lblVarDetalhe");
            lblVarAtual = Ui.Achar<TextBlock>(Raiz, "lblVarAtual");
            lblPasta = Ui.Achar<TextBlock>(Raiz, "lblPasta");
            lblResumo = Ui.Achar<TextBlock>(Raiz, "lblResumo");
            lblVazio = Ui.Achar<TextBlock>(Raiz, "lblDiscoVazio");
            barVar = Ui.Achar<ProgressBar>(Raiz, "barVarredura");
            btnParar = Ui.Achar<Button>(Raiz, "btnPararVarredura");
            btnSubir = Ui.Achar<Button>(Raiz, "btnSubir");
            btnAnalisar = Ui.Achar<Button>(Raiz, "btnAnalisarCaminho");
            btnProcurar = Ui.Achar<Button>(Raiz, "btnProcurarPasta");
            rbPastas = Ui.Achar<RadioButton>(Raiz, "rbPastas");
            rbArquivos = Ui.Achar<RadioButton>(Raiz, "rbArquivos");
            rbTipos = Ui.Achar<RadioButton>(Raiz, "rbTipos");
            rbMaior = Ui.Achar<RadioButton>(Raiz, "rbMaior");
            rbMenor = Ui.Achar<RadioButton>(Raiz, "rbMenor");
            lista = Ui.Achar<ListView>(Raiz, "lstDisco");
            colNome = Ui.Achar<GridViewColumnHeader>(Raiz, "colNome");
            colTamanho = Ui.Achar<GridViewColumnHeader>(Raiz, "colTamanho");
            colInfo = Ui.Achar<GridViewColumnHeader>(Raiz, "colInfo");
            colData = Ui.Achar<GridViewColumnHeader>(Raiz, "colData");
            Ui.Dica(txtCaminho, Ui.Achar<TextBlock>(Raiz, "lblCaminhoDica"));

            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (s, e) => Tique();
            btnParar.Click += (s, e) => { if (scan != null && !scan.Done) { cancelado = true; scan.Cancel = true; btnParar.IsEnabled = false; lblVarTitulo.Text = "Parando..."; } };
            btnAnalisar.Click += (s, e) => { var c = txtCaminho.Text.Trim(); if (c.Length > 0) Analisar(c); else txtCaminho.Focus(); };
            txtCaminho.KeyDown += (s, e) => { if (e.Key == Key.Enter) { var c = txtCaminho.Text.Trim(); if (c.Length > 0) Analisar(c); e.Handled = true; } };
            btnProcurar.Click += (s, e) =>
            {
                using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Escolha a pasta que você quer analisar", ShowNewFolderButton = false })
                    if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(d.SelectedPath)) Analisar(d.SelectedPath);
            };

            foreach (var rb in new[] { rbPastas, rbArquivos, rbTipos }) rb.Checked += (s, e) => Atualizar();
            rbMaior.Checked += (s, e) => { if (!ignorarOrdem) { OrdemTamanho(true); Atualizar(); } };
            rbMenor.Checked += (s, e) => { if (!ignorarOrdem) { OrdemTamanho(false); Atualizar(); } };
            lista.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                var h = e.OriginalSource as GridViewColumnHeader;
                if (h == null || !(h.Tag is string)) return;
                var c = (string)h.Tag;
                bool d = c == campo ? !desc : c != "Nome";
                if (c == "Tamanho") OrdemTamanho(d);
                else { campo = c; desc = d; ignorarOrdem = true; rbMaior.IsChecked = false; rbMenor.IsChecked = false; ignorarOrdem = false; }
                Atualizar();
            }));
            btnSubir.Click += (s, e) => { if (noAtual != null && noAtual.Parent != null) { noAtual = noAtual.Parent; Atualizar(); } };
            lista.MouseDoubleClick += (s, e) =>
            {
                var i = lista.SelectedItem as ItemDisco; if (i == null) return;
                if (i.Tipo == "pasta") Entrar(i); else if (i.Tipo == "arquivo") MostrarNoExplorer(i.Caminho);
            };
            lista.KeyDown += (s, e) =>
            {
                var i = lista.SelectedItem as ItemDisco;
                if (e.Key == Key.Back && Vista() == "pastas" && noAtual != null && noAtual.Parent != null) { noAtual = noAtual.Parent; Atualizar(); e.Handled = true; }
                else if (e.Key == Key.Enter && i != null && i.Tipo == "pasta") { Entrar(i); e.Handled = true; }
                else if (e.Key == Key.Delete && i != null && i.Tipo != "tipo") { Apagar(i); e.Handled = true; }
            };
            var menu = Ui.Achar<ContextMenu>(Raiz, "menuDisco");
            var miAbrir = Ui.Achar<MenuItem>(Raiz, "miAbrir"); var miExp = Ui.Achar<MenuItem>(Raiz, "miExplorer");
            var miCop = Ui.Achar<MenuItem>(Raiz, "miCopiar"); var miLix = Ui.Achar<MenuItem>(Raiz, "miLixeira");
            menu.Opened += (s, e) =>
            {
                var i = lista.SelectedItem as ItemDisco;
                bool ok = i != null && i.Tipo != "tipo";
                foreach (var m in new[] { miAbrir, miExp, miCop, miLix }) m.IsEnabled = ok;
                miLix.Header = i != null && i.Caminho != null && i.Caminho.StartsWith(@"\\") ? "Apagar definitivamente" : "Enviar para a Lixeira";
            };
            miAbrir.Click += (s, e) =>
            {
                var i = lista.SelectedItem as ItemDisco; if (i == null) return;
                if (i.Tipo == "pasta") { if (Vista() == "pastas") Entrar(i); else Ui.Abrir("explorer.exe", "\"" + i.Caminho + "\""); }
                else Ui.Abrir(i.Caminho);
            };
            miExp.Click += (s, e) => { var i = lista.SelectedItem as ItemDisco; if (i != null) MostrarNoExplorer(i.Caminho); };
            miCop.Click += (s, e) => { var i = lista.SelectedItem as ItemDisco; if (i != null) Clipboard.SetText(i.Caminho); };
            miLix.Click += (s, e) => { var i = lista.SelectedItem as ItemDisco; if (i != null) Apagar(i); };

            // Excluir o PERFIL do usuário (pasta + registro, como o .ps1), só em \\PC\C$\Users\<nome>
            var miPerfil = new MenuItem { Header = "Excluir o perfil deste usuário...", Tag = "\uE77B" };
            menu.Items.Add(miPerfil);
            Func<ItemDisco, System.Text.RegularExpressions.Match> perfilDe = i => i == null || i.Tipo != "pasta" || i.Caminho == null ? System.Text.RegularExpressions.Match.Empty
                : System.Text.RegularExpressions.Regex.Match(i.Caminho.TrimEnd('\\'), @"^\\\\([^\\]+)\\C\$\\Users\\([^\\]+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            menu.Opened += (s, e) => miPerfil.Visibility = perfilDe(lista.SelectedItem as ItemDisco).Success ? Visibility.Visible : Visibility.Collapsed;
            miPerfil.Click += (s, e) =>
            {
                var i = lista.SelectedItem as ItemDisco;
                var m = perfilDe(i); if (!m.Success) return;
                string pc = m.Groups[1].Value, nome = m.Groups[2].Value;
                Tarefa.Rodar(() => Acoes.Perfis(pc), perfis =>
                {
                    var p = perfis.FirstOrDefault(x => string.Equals(System.IO.Path.GetFileName(x.Caminho), nome, StringComparison.OrdinalIgnoreCase));
                    if (p == null) { Dialogo.Aviso("Perfil", "Este usuário não tem um perfil do Windows registrado para excluir."); return; }
                    if (p.Carregado) { Dialogo.Aviso("Perfil em uso", "O usuário está logado. Faça logoff antes de excluir o perfil."); return; }
                    if (!SenhaPerfil.Confirmar("Excluir o PERFIL de '" + nome + "' em " + pc + "?\n\nRemove a pasta " + p.Caminho + " e a referência do Windows, liberando " + i.TamanhoTexto + ". A conta de rede do usuário não é afetada.")) return;
                    Tarefa.Rodar(() => Acoes.ExcluirPerfil(pc, p.Sid), r =>
                    {
                        LogSuporte.Gravar(pc, nome, "EXCLUIR PERFIL", r.Ok ? "OK (" + r.Saida + ")" : "ERRO: " + r.Erro);
                        if (r.Ok) { Kit.Avisar("Perfil de " + nome + " excluído"); Dialogo.Mostrar("Perfil excluído", "Perfil de " + nome + " excluído em " + pc + ". Analise de novo para atualizar os tamanhos.", "ok"); }
                        else Dialogo.Aviso("Não foi possível excluir", r.Erro);
                    });
                }, ex => Dialogo.Aviso("Perfil", ex.Message));
            };
        }

        public void AoMostrar() { AtualizarDrives(); }

        // ---------------- unidades
        void AtualizarDrives()
        {
            if (scan != null && !scan.Done) return;
            painelDrives.Children.Clear();
            var estilo = (Style)Application.Current.Resources["CartaoDisco"];
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable)) continue;
                    double total = d.TotalSize, livre = d.TotalFreeSpace, usado = total - livre, pct = total > 0 ? usado * 100 / total : 0;
                    string rotulo = !string.IsNullOrEmpty(d.VolumeLabel) ? d.VolumeLabel : (d.DriveType == DriveType.Removable ? "Removível" : "Disco local");
                    string letra = d.Name.TrimEnd('\\');
                    var b = new Button { Style = estilo, Tag = d.RootDirectory.FullName, ToolTip = "Clique para analisar " + letra };
                    var sp = new StackPanel();
                    var topo = new DockPanel();
                    var ic = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(10) };
                    ic.SetResourceReference(Border.BackgroundProperty, "DestaqueSuave");
                    var g = Ui.Glifo("\uEDA2", 16, null); g.SetResourceReference(TextBlock.ForegroundProperty, "Destaque");
                    ic.Child = g;
                    DockPanel.SetDock(ic, Dock.Left);
                    var tPct = new TextBlock { Text = pct.ToString("N0") + "%", FontSize = 18, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                    tPct.SetResourceReference(TextBlock.ForegroundProperty, pct >= 90 ? "Vermelho" : pct >= 75 ? "Amarelo" : "Texto");
                    DockPanel.SetDock(tPct, Dock.Right);
                    var nomes = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                    var n1 = new TextBlock { Text = rotulo + " (" + letra + ")", FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                    n1.SetResourceReference(TextBlock.ForegroundProperty, "Texto");
                    var n2 = new TextBlock { Text = d.DriveFormat + " · " + Ui.Tamanho(total), FontSize = 11 };
                    n2.SetResourceReference(TextBlock.ForegroundProperty, "TextoFraco");
                    nomes.Children.Add(n1); nomes.Children.Add(n2);
                    topo.Children.Add(ic); topo.Children.Add(tPct); topo.Children.Add(nomes);
                    var barra = new ProgressBar { Style = (Style)Application.Current.Resources["Barra"], Value = pct, Margin = new Thickness(0, 14, 0, 8) };
                    if (pct >= 90) barra.SetResourceReference(Control.ForegroundProperty, "Vermelho");
                    else if (pct >= 75) barra.SetResourceReference(Control.ForegroundProperty, "Amarelo");
                    var rod = new TextBlock { Text = Ui.Tamanho(livre) + " livres de " + Ui.Tamanho(total), FontSize = 12 };
                    rod.SetResourceReference(TextBlock.ForegroundProperty, "TextoSec");
                    sp.Children.Add(topo); sp.Children.Add(barra); sp.Children.Add(rod);
                    b.Content = sp;
                    b.Click += (s, e) => Analisar((string)((Button)s).Tag);
                    painelDrives.Children.Add(b);
                }
                catch { }
            }
        }

        // ---------------- varredura
        public void Analisar(string caminho)
        {
            if (scan != null && !scan.Done) { Dialogo.Aviso("Análise em andamento", "Espere a análise atual terminar ou clique em Parar."); return; }
            caminho = caminho.Trim().Trim('"');
            if (caminho.Length == 2 && caminho[1] == ':') caminho += "\\";
            if (!Directory.Exists(caminho)) { Dialogo.Aviso("Pasta não encontrada", "Não foi possível abrir:\n\n" + caminho + "\n\nPara outro PC, use \\\\NOME-DO-PC\\C$ (precisa ser administrador nele)."); return; }
            txtCaminho.Text = caminho;
            usadoEsperado = 0;
            try
            {
                ulong lu, tot, lt;
                if (GetDiskFreeSpaceEx(caminho, out lu, out tot, out lt) && IsRaiz(caminho)) usadoEsperado = (long)(tot - lt);
            }
            catch { }
            scan = new DiskScanner { TopN = 1000 };
            cancelado = false;
            noAtual = null;
            boxInicio.Visibility = Visibility.Collapsed;
            boxResultados.Visibility = Visibility.Collapsed;
            boxVarredura.Visibility = Visibility.Visible;
            btnParar.IsEnabled = true;
            lblVarTitulo.Text = "Analisando " + caminho;
            barVar.Value = 0; lblVarPct.Text = ""; lblVarDetalhe.Text = "Começando..."; lblVarAtual.Text = "";
            Habilitar(false);
            scan.Start(caminho);
            timer.Start();
            if (Janelas.Ilha != null) Janelas.Ilha.Avisar("Analisando " + caminho, 3);
        }

        static bool IsRaiz(string c)
        {
            var r = Path.GetPathRoot(c) ?? "";
            return string.Equals(r.TrimEnd('\\'), c.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        void Habilitar(bool sim)
        {
            foreach (UIElement c in painelDrives.Children) c.IsEnabled = sim;
            btnAnalisar.IsEnabled = sim; btnProcurar.IsEnabled = sim; txtCaminho.IsEnabled = sim;
        }

        void Tique()
        {
            var s = scan;
            if (s == null) { timer.Stop(); return; }
            if (usadoEsperado > 0)
            {
                double pct = Math.Min(99.0, s.BytesScanned * 100.0 / usadoEsperado);
                barVar.IsIndeterminate = false;
                barVar.Value = pct; lblVarPct.Text = pct.ToString("N0") + "%";
            }
            else barVar.IsIndeterminate = true;
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            lblVarDetalhe.Text = s.FilesScanned.ToString("N0", pt) + " arquivos · " + s.DirsScanned.ToString("N0", pt) + " pastas · " + Ui.Tamanho(s.BytesScanned) + " lidos";
            lblVarAtual.Text = s.Current;
            if (s.Done) { timer.Stop(); Concluir(); }
        }

        void Concluir()
        {
            barVar.IsIndeterminate = false;
            boxVarredura.Visibility = Visibility.Collapsed;
            Habilitar(true);
            if (!string.IsNullOrEmpty(scan.Error) || scan.Root == null)
            {
                boxInicio.Visibility = Visibility.Visible;
                Dialogo.Mostrar("Não foi possível analisar", scan.Error ?? "Erro desconhecido.", "perigo");
                return;
            }
            noAtual = scan.Root;
            boxResultados.Visibility = Visibility.Visible;
            rbPastas.IsChecked = true;
            Atualizar();
            var seg = (scan.Finished - scan.Started).TotalSeconds;
            var msg = "Análise concluída: " + Ui.Tamanho(scan.Root.Size) + " em " + seg.ToString("N0") + " s" + (scan.DeniedDirs > 0 ? " · " + scan.DeniedDirs + " pasta(s) sem acesso" : "") + (cancelado ? " (parcial)" : "");
            if (Janelas.Ilha != null) Janelas.Ilha.Avisar(msg, 5);
        }

        // ---------------- lista
        string Vista() { return rbArquivos.IsChecked == true ? "arquivos" : rbTipos.IsChecked == true ? "tipos" : "pastas"; }

        void OrdemTamanho(bool d)
        {
            campo = "Tamanho"; desc = d;
            ignorarOrdem = true;
            rbMaior.IsChecked = d; rbMenor.IsChecked = !d;
            ignorarOrdem = false;
        }

        static Tuple<string, Brush> IconeArquivo(string nome)
        {
            var ext = (Path.GetExtension(nome) ?? "").ToLowerInvariant();
            if (extVideo.Contains(ext)) return Tuple.Create("\uE714", corVideo);
            if (extImagem.Contains(ext)) return Tuple.Create("\uEB9F", corImagem);
            if (extAudio.Contains(ext)) return Tuple.Create("\uE8D6", corAudio);
            if (extPacote.Contains(ext)) return Tuple.Create("\uE7B8", corPacote);
            return Tuple.Create("\uE8A5", corArquivo);
        }

        static ItemDisco Novo(string tipo, string nome, string caminho, long tam, double baseTotal, string info, double infoOrdem, DateTime data, DirNode no, string icone, Brush cor)
        {
            double pct = baseTotal > 0 ? Math.Min(100.0, tam * 100.0 / baseTotal) : 0;
            string pctTxt = pct >= 10 ? pct.ToString("N0") + "%" : pct >= 0.1 ? pct.ToString("N1") + "%" : tam > 0 ? "<0,1%" : "0%";
            return new ItemDisco
            {
                Tipo = tipo, Nome = nome, Caminho = caminho, Tamanho = tam, TamanhoTexto = Ui.Tamanho(tam), Pct = pct, PctTexto = pctTxt,
                Info = info, InfoOrdem = infoOrdem, Data = data, DataTexto = data > new DateTime(1980, 1, 1) ? data.ToString("dd/MM/yyyy HH:mm") : "",
                No = no, Icone = icone, CorIcone = cor
            };
        }

        void Atualizar()
        {
            if (scan == null || scan.Root == null) return;
            var vista = Vista();
            var itens = new List<ItemDisco>();
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            double raizTotal = Math.Max(1.0, scan.Root.Size);
            if (vista == "pastas")
            {
                if (noAtual == null) noAtual = scan.Root;
                double baseT = Math.Max(1.0, noAtual.Size);
                foreach (var c in noAtual.Children)
                {
                    string info; string ic; Brush cor;
                    if (c.Denied) { info = "sem acesso"; ic = "\uE72E"; cor = corNegado; }
                    else { info = c.Files.ToString("N0", pt) + " arquivo(s)" + (c.Folders > 0 ? " · " + c.Folders.ToString("N0", pt) + " pasta(s)" : ""); ic = "\uE8B7"; cor = corPasta; }
                    itens.Add(Novo("pasta", c.Name, c.Path, c.Size, baseT, info, c.Files, c.Modified, c, ic, cor));
                }
                try
                {
                    int n = 0;
                    foreach (var f in new DirectoryInfo(noAtual.Path).EnumerateFiles())
                    {
                        if (++n > 20000) break;
                        var ia = IconeArquivo(f.Name);
                        var ext = f.Extension.ToLowerInvariant();
                        string d; if (!tipos.TryGetValue(ext, out d)) d = ext.Length > 0 ? "arquivo " + ext : "arquivo";
                        itens.Add(Novo("arquivo", f.Name, f.FullName, f.Length, baseT, d, -1, f.LastWriteTime, null, ia.Item1, ia.Item2));
                    }
                }
                catch { }
                lblPasta.Text = noAtual.Path;
                btnSubir.IsEnabled = noAtual.Parent != null;
                btnSubir.Visibility = Visibility.Visible;
                lblResumo.Text = Ui.Tamanho(noAtual.Size) + " · " + noAtual.Files.ToString("N0", pt) + " arquivos · " + noAtual.Folders.ToString("N0", pt) + " pastas";
                colInfo.Tag = "Info";
            }
            else if (vista == "arquivos")
            {
                foreach (var f in scan.GetTopFiles())
                {
                    var ia = IconeArquivo(f.Name);
                    itens.Add(Novo("arquivo", f.Name, f.Path, f.Size, raizTotal, Path.GetDirectoryName(f.Path), 0, f.Modified, null, ia.Item1, ia.Item2));
                }
                long soma = itens.Sum(i => i.Tamanho);
                lblPasta.Text = "Os " + itens.Count + " maiores arquivos de " + scan.Root.Path;
                btnSubir.Visibility = Visibility.Collapsed;
                lblResumo.Text = "juntos ocupam " + Ui.Tamanho(soma);
            }
            else
            {
                var exts = scan.GetExtensions();
                foreach (var e in exts.Take(400))
                {
                    string d; string nome = tipos.TryGetValue(e.Ext, out d) ? e.Ext + "  ·  " + d : e.Ext;
                    var ia = IconeArquivo("x" + e.Ext);
                    itens.Add(Novo("tipo", nome, e.Ext, e.Size, raizTotal, e.Count.ToString("N0", pt) + " arquivo(s)", e.Count, DateTime.MinValue, null, ia.Item1, ia.Item2 == corArquivo ? corTipo : ia.Item2));
                }
                lblPasta.Text = "Espaço por tipo de arquivo em " + scan.Root.Path;
                btnSubir.Visibility = Visibility.Collapsed;
                lblResumo.Text = exts.Count + " tipos diferentes";
            }

            IEnumerable<ItemDisco> ord;
            Func<ItemDisco, object> chave;
            switch (campo)
            {
                case "Nome": chave = i => i.Nome; break;
                case "Data": chave = i => i.Data; break;
                case "Info": chave = vista == "arquivos" ? (Func<ItemDisco, object>)(i => i.Info) : (i => i.InfoOrdem); break;
                default: chave = i => i.Tamanho; break;
            }
            ord = desc ? itens.OrderByDescending(chave).ThenBy(i => i.Nome) : itens.OrderBy(chave).ThenBy(i => i.Nome);
            var lst = ord.ToList();
            lista.ItemsSource = lst;
            lblVazio.Visibility = lst.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (lst.Count > 0) lista.ScrollIntoView(lst[0]);

            string seta = desc ? " \u25BC" : " \u25B2";
            colNome.Content = "NOME" + (campo == "Nome" ? seta : "");
            colTamanho.Content = "TAMANHO" + (campo == "Tamanho" ? seta : "");
            colInfo.Content = (vista == "pastas" ? "ITENS" : vista == "arquivos" ? "PASTA" : "ARQUIVOS") + (campo == "Info" ? seta : "");
            colData.Content = "MODIFICADO" + (campo == "Data" ? seta : "");
        }

        void Entrar(ItemDisco i)
        {
            if (i == null || i.Tipo != "pasta" || i.No == null) return;
            if (i.No.Denied) { Dialogo.Aviso("Sem acesso", "O Windows não deixou ler esta pasta:\n\n" + i.Caminho); return; }
            noAtual = i.No;
            rbPastas.IsChecked = true;
            Atualizar();
        }

        static void MostrarNoExplorer(string c) { if (File.Exists(c) || Directory.Exists(c)) Ui.Abrir("explorer.exe", "/select,\"" + c + "\""); }

        // ---------------- apagar (com proteção do sistema)
        static string Protegido(string caminho)
        {
            var c = caminho.TrimEnd('\\');
            var raiz = (Path.GetPathRoot(c) ?? "").TrimEnd('\\');
            if (c.Length <= raiz.Length) return "Não é possível apagar a raiz de um disco.";
            var rel = c.Substring(raiz.Length).TrimStart('\\');
            var p = rel.Split('\\');
            string a = p[0].ToLowerInvariant();
            if (a == "windows") return "Arquivos dentro da pasta do Windows não devem ser apagados à mão: isso pode impedir o Windows de iniciar.";
            if (p.Length == 1 && new[] { "program files", "program files (x86)", "programdata", "users", "recovery", "system volume information", "$recycle.bin", "boot" }.Contains(a))
                return "Esta é uma pasta do sistema. Entre nela e apague só o que não precisa.";
            if (a == "users" && p.Length == 2) return "Esta é a pasta de um perfil de usuário inteiro. Entre nela e apague só o que não precisa.";
            if (a == "users" && p.Length == 3 && new[] { "appdata", "desktop", "documents", "downloads", "pictures", "videos", "music", "onedrive" }.Contains(p[2].ToLowerInvariant()))
                return "Esta é uma pasta padrão do perfil. Entre nela e apague só o que não precisa.";
            if (a == "users" && p.Length == 4 && p[2].ToLowerInvariant() == "appdata") return "Esta é uma pasta padrão do perfil. Entre nela e apague só o que não precisa.";
            var folha = p[p.Length - 1].ToLowerInvariant();
            if (folha == "hiberfil.sys") return "O hiberfil.sys é o arquivo de hibernação. Para liberar esse espaço, desative a hibernação (powercfg /hibernate off).";
            if (new[] { "pagefile.sys", "swapfile.sys", "dumpstack.log.tmp" }.Contains(folha)) return "Este arquivo é usado pelo Windows e não pode ser apagado.";
            return null;
        }

        void Apagar(ItemDisco i)
        {
            if (i == null || i.Tipo == "tipo") return;
            var motivo = Protegido(i.Caminho);
            if (motivo != null) { Dialogo.Aviso("Protegido", motivo); return; }
            bool remoto = i.Caminho.StartsWith(@"\\");
            string oque = i.Tipo == "pasta" ? "a pasta" : "o arquivo";
            string texto = remoto
                ? "Em outro computador a Lixeira não funciona: " + oque + " será APAGADO DEFINITIVAMENTE.\n\n" + i.Caminho + "\n\nTamanho: " + i.TamanhoTexto
                : "Enviar " + oque + " para a Lixeira?\n\n" + i.Caminho + "\n\nTamanho: " + i.TamanhoTexto;
            if (!Dialogo.Mostrar(remoto ? "Apagar definitivamente" : "Enviar para a Lixeira", texto, "perigo", remoto ? "Apagar definitivamente" : "Enviar para a Lixeira", "Cancelar")) return;
            try
            {
                var ui = Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs;
                var lix = remoto ? Microsoft.VisualBasic.FileIO.RecycleOption.DeletePermanently : Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin;
                if (i.Tipo == "pasta") Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(i.Caminho, ui, lix);
                else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(i.Caminho, ui, lix);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Dialogo.Mostrar("Não foi possível apagar", ex.Message, "perigo"); return; }
            if (File.Exists(i.Caminho) || Directory.Exists(i.Caminho)) return;

            if (i.Tipo == "pasta")
            {
                var no = i.No ?? scan.FindNode(i.Caminho);
                if (no != null && no.Parent != null)
                {
                    no.Parent.Children.Remove(no);
                    DiskScanner.Subtract(no.Parent, no.Size, no.Files, no.Folders + 1);
                }
                scan.ForgetFolder(i.Caminho);
            }
            else
            {
                var pai = scan.FindNode(Path.GetDirectoryName(i.Caminho));
                if (pai != null)
                {
                    pai.OwnFiles = Math.Max(0, pai.OwnFiles - 1);
                    pai.OwnFilesSize = Math.Max(0, pai.OwnFilesSize - i.Tamanho);
                    DiskScanner.Subtract(pai, i.Tamanho, 1, 0);
                }
                scan.ForgetFile(i.Caminho);
            }
            if (Janelas.Ilha != null) Janelas.Ilha.Avisar((remoto ? "Apagado: " : "Na Lixeira: ") + i.Nome + " · " + i.TamanhoTexto, 4);
            Atualizar();
        }
    }
}
