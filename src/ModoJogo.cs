using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace OmniTune
{
    public class ProgramaJogo { public string Nome = "", Caminho = ""; }

    // Guardado em arquivo: se o PC reiniciar no meio do jogo, dá para voltar tudo do mesmo jeito
    public class EstadoJogo { public string Desde = ""; public Valor Plano; public bool Indexacao; public List<string> Fechados = new List<string>(); }

    public static class ModoJogo
    {
        static string Arquivo { get { return Path.Combine(App.PastaDados, "modojogo.json"); } }
        public static event Action Mudou;
        public static bool Ativo { get { return File.Exists(Arquivo); } }
        static void Avisar() { if (Mudou != null && Application.Current != null) Application.Current.Dispatcher.BeginInvoke(Mudou); }

        static void Guardar(EstadoJogo e) { if (!Json.Gravar(Arquivo, e)) throw new Exception("Não foi possível guardar o estado do Modo jogo, então nada foi mudado."); }

        // ---------------------------------------------------------------- ligar e desligar (fora da interface)
        public static List<string> Ligar(Tarefa t)
        {
            var r = new List<string>(); var c = Config.Atual;
            if (Ativo) return r;
            var plano = Valor.De("energia", "", Valor.Maximo); var antes = plano.Ler();
            if (App.Simular)
            {
                r.Add(antes.Igual(plano) ? "O plano de energia já é o Desempenho Máximo" : "Plano de energia: " + antes + " → Desempenho Máximo");
                foreach (var p in c.JogoProgramas) { var ps = Processos(p.Caminho); r.Add(p.Nome + (ps.Count > 0 ? " seria fechado" : " não está aberto")); foreach (var x in ps) x.Dispose(); }
                if (c.JogoPausarIndexacao) r.Add("A indexação de pesquisa seria pausada");
                r.Add("A memória seria liberada");
                return r;
            }
            var e = new EstadoJogo { Desde = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), Plano = antes };
            Guardar(e);   // antes de qualquer mudança
            t.Progresso(10, "Modo jogo: plano de energia");
            try { if (!antes.Igual(plano)) plano.Gravar(); } catch (Exception ex) { r.Add("Plano de energia: " + ex.Message); }
            int n = 0;
            foreach (var p in c.JogoProgramas)
            {
                t.Progresso(20 + 40.0 * n++ / c.JogoProgramas.Count, "Modo jogo: fechando " + p.Nome);
                try
                {
                    var ps = Processos(p.Caminho); var real = ps.Count == 0 ? "" : Caminho(ps[0].Id);   // o caminho de agora, para reabrir
                    foreach (var x in ps) x.Dispose();
                    bool fechou; var msg = Fechar(p, out fechou);
                    if (fechou) { e.Fechados.Add(real); Guardar(e); }
                    if (msg != null) r.Add(msg);
                }
                catch (Exception ex) { r.Add(p.Nome + ": " + ex.Message); }
            }
            if (c.JogoPausarIndexacao)
                try
                {
                    t.Progresso(70, "Modo jogo: pausando a indexação");
                    using (var s = new ServiceController("WSearch"))
                        if (s.Status == ServiceControllerStatus.Running) { e.Indexacao = true; Guardar(e); s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); }
                }
                catch (Exception ex) { r.Add("Indexação: " + ex.Message); }
            t.Progresso(85, "Modo jogo: liberando memória");
            long b = Sistema.LiberarRam();
            Historico.Registrar("jogo", "Modo jogo ligado", (e.Fechados.Count == 0 ? "Nenhum programa fechado" : e.Fechados.Count + (e.Fechados.Count == 1 ? " programa fechado" : " programas fechados")) + ", " + Ui.Tamanho(b) + " de memória liberados.");
            foreach (var x in r) App.Log("Modo jogo: " + x);
            Avisar();
            return r;
        }

        public static List<string> Desligar(Tarefa t)
        {
            var r = new List<string>();
            if (!Ativo) return r;
            if (App.Simular) { r.Add("O plano de energia, a indexação e os programas voltariam como estavam"); return r; }
            var e = Json.Ler<EstadoJogo>(Arquivo);
            if (e == null) { File.Delete(Arquivo); Avisar(); r.Add("O estado guardado estava estragado. Confira o plano de energia do Windows."); return r; }
            t.Progresso(20, "Modo jogo: voltando o plano de energia");
            // Se o plano não voltar, o modo continua ligado para poder tentar de novo
            if (e.Plano != null && !e.Plano.Ler().Igual(e.Plano)) e.Plano.Gravar();
            if (e.Indexacao)
                try { t.Progresso(50, "Modo jogo: religando a indexação"); using (var s = new ServiceController("WSearch")) if (s.Status == ServiceControllerStatus.Stopped) s.Start(); }
                catch (Exception ex) { r.Add("A indexação volta quando o PC reiniciar. " + ex.Message); }
            if (Config.Atual.JogoReabrir)
                foreach (var p in e.Fechados)
                {
                    t.Progresso(80, "Modo jogo: reabrindo programas");
                    // Pelo Explorer, para o programa abrir com permissão normal e não como administrador
                    try
                    {
                        var ps = Processos(p); foreach (var x in ps) x.Dispose();
                        if (ps.Count == 0 && File.Exists(p)) Process.Start(Path.Combine(Locais.Windows, "explorer.exe"), "\"" + p + "\"").Dispose();
                    }
                    catch (Exception ex) { r.Add(Path.GetFileName(p) + ": " + ex.Message); }
                }
            File.Delete(Arquivo);
            Historico.Registrar("jogo", "Modo jogo desligado", "Tudo voltou como estava.");
            Avisar();
            return r;
        }

        // ---------------------------------------------------------------- programas
        delegate bool ParaJanela(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(ParaJanela f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int a, bool b, int p);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int t);

        static string Caminho(int pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return "";
            try { int t = 1024; var s = new StringBuilder(t); return QueryFullProcessImageName(h, 0, s, ref t) ? s.ToString() : ""; } finally { CloseHandle(h); }
        }

        // Nunca fecha o Windows, o próprio OmniTune nem antitrapaça
        public static bool PodeFechar(string caminho)
        {
            if (string.IsNullOrEmpty(caminho) || caminho.StartsWith(Locais.Windows + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(caminho, Caminho(Process.GetCurrentProcess().Id), StringComparison.OrdinalIgnoreCase)) return false;
            return !new[] { "vanguard", "easyanticheat", "battleye", "faceit", "windows defender", @"\windowsapps\", "gameinput", "xboxservice" }.Any(x => caminho.ToLowerInvariant().Contains(x));
        }

        // Discord e outros trocam de pasta a cada atualização (app-1.0.9): o número da versão não conta na comparação
        static string SemVersao(string c) { return System.Text.RegularExpressions.Regex.Replace(c, @"\\(app-)?\d+(\.\d+)+(?=\\)", @"\*"); }

        static List<Process> Processos(string caminho)
        {
            var l = new List<Process>(); int sessao; using (var eu = Process.GetCurrentProcess()) sessao = eu.SessionId;
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(caminho)))
                if (p.SessionId == sessao && string.Equals(SemVersao(Caminho(p.Id)), SemVersao(caminho), StringComparison.OrdinalIgnoreCase)) l.Add(p); else p.Dispose();
            return l;
        }

        static List<IntPtr> Janelas(HashSet<int> pids)
        {
            var l = new List<IntPtr>();
            EnumWindows((h, x) => { int p; GetWindowThreadProcessId(h, out p); if (pids.Contains(p) && IsWindowVisible(h) && GetWindowTextLength(h) > 0) l.Add(h); return true; }, IntPtr.Zero);
            return l;
        }

        // Pede para fechar, como o X da janela. Se ainda houver janela aberta (ex.: "deseja salvar?"), respeita e deixa.
        // Só encerra à força o que ficou sem janela nenhuma, escondido perto do relógio.
        public static string Fechar(ProgramaJogo p, out bool fechou)
        {
            fechou = false;
            if (!PodeFechar(p.Caminho)) return p.Nome + " é protegido e não foi fechado.";
            var ps = Processos(p.Caminho);
            if (ps.Count == 0) return null;
            foreach (var h in Janelas(new HashSet<int>(ps.Select(x => x.Id)))) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
            foreach (var x in ps) x.Dispose();
            var fim = DateTime.Now.AddSeconds(8);
            while (true)
            {
                ps = Processos(p.Caminho);
                var ids = new HashSet<int>(ps.Select(x => x.Id));
                try
                {
                    if (ps.Count == 0) { fechou = true; return null; }
                    if (DateTime.Now > fim)
                    {
                        if (Janelas(ids).Count > 0) return p.Nome + " ainda tem uma janela aberta e foi deixado como está.";
                        foreach (var x in ps) try { x.Kill(); x.WaitForExit(3000); } catch (InvalidOperationException) { }   // já tinha saído
                        fechou = true;
                        return null;
                    }
                }
                finally { foreach (var x in ps) x.Dispose(); }
                Thread.Sleep(150);
            }
        }

        // Programas abertos agora que fazem sentido oferecer para fechar
        public static List<ProgramaJogo> Abertos()
        {
            var d = new Dictionary<string, ProgramaJogo>(StringComparer.OrdinalIgnoreCase); int sessao; using (var eu = Process.GetCurrentProcess()) sessao = eu.SessionId;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (p.SessionId != sessao) continue;
                    var c = Caminho(p.Id);
                    if (!PodeFechar(c) || d.ContainsKey(c)) continue;
                    string nome = "";
                    try { nome = FileVersionInfo.GetVersionInfo(c).FileDescription; } catch { }
                    d[c] = new ProgramaJogo { Nome = string.IsNullOrWhiteSpace(nome) ? Path.GetFileNameWithoutExtension(c) : nome.Trim(), Caminho = c };
                }
            return d.Values.OrderBy(x => x.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // ---------------------------------------------------------------- na interface
        public static void Alternar(bool peloAtalho = false)
        {
            if (Tarefa.Atual != null) { Principal.Atual.Avisar("Espere a tarefa atual terminar"); return; }
            bool ligar = !Ativo;
            Tarefa.Rodar<List<string>>(ligar ? "Ligando o Modo jogo" : "Desligando o Modo jogo", t => ligar ? Ligar(t) : Desligar(t), r =>
            {
                Principal.Atual.Avisar(App.Simular ? "Simulação: nada foi mudado" : ligar ? "Modo jogo ligado" : "Modo jogo desligado");
                if (peloAtalho) { System.Media.SystemSounds.Asterisk.Play(); if (!App.Simular) return; }   // no meio do jogo, um som basta
                if (App.Simular) Dialogo.Mostrar("Simulação: nada foi mudado", string.Join("\n", r.Select(x => "• " + x)));
                else if (r.Count > 0) Dialogo.Mostrar(ligar ? "Modo jogo ligado" : "Modo jogo desligado", string.Join("\n", r.Select(x => "• " + x)), "aviso");
            }, e => { Avisar(); Dialogo.Aviso("Modo jogo", e.Message); });
        }

        // ---- atalho de teclado: Ctrl + Alt + J, de qualquer lugar enquanto o OmniTune estiver aberto
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint tecla);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        const int IdAtalho = 0x4A47;
        static IntPtr janela;

        public static void PrepararAtalho(Window w)
        {
            janela = new WindowInteropHelper(w).EnsureHandle();
            HwndSource.FromHwnd(janela).AddHook((IntPtr h, int m, IntPtr wp, IntPtr lp, ref bool feito) =>
            {
                if (m == 0x312 && wp.ToInt32() == IdAtalho) { feito = true; w.Dispatcher.BeginInvoke(new Action(() => Alternar(true))); }
                return IntPtr.Zero;
            });
            if (Config.Atual.JogoAtalho && !Atalho(true)) App.Log("Ctrl+Alt+J já está em uso por outro programa");
        }
        public static bool Atalho(bool ligar)
        {
            UnregisterHotKey(janela, IdAtalho);
            return !ligar || RegisterHotKey(janela, IdAtalho, 0x4003, 0x4A);   // Ctrl + Alt, sem repetir ao segurar
        }
    }

    public class PaginaJogos
    {
        public readonly FrameworkElement Raiz;
        readonly TextBlock titulo, desc;
        readonly WrapPanel botoes;
        readonly StackPanel programas;

        public PaginaJogos(Area a)
        {
            StackPanel corpo;
            Raiz = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));
            var topo = Kit.Cartao(corpo);
            titulo = Kit.Add(topo, Kit.Texto("", "Texto", 18, true));
            desc = Kit.Add(topo, Kit.Texto("", "TextoSec", 12.5));
            desc.Margin = new Thickness(0, 3, 0, 0);
            botoes = Kit.Linha(topo, 14); botoes.Margin = new Thickness(0, 14, 0, -8);
            programas = Kit.Cartao(corpo, "Programas para fechar");
            var op = Kit.Cartao(corpo, "Opções");
            var c = Config.Atual;
            Kit.Interruptor(op, "Reabrir os programas depois", c.JogoReabrir, "Ao desligar o Modo jogo, abre de novo o que foi fechado.", v => { c.JogoReabrir = v; Config.Salvar(); });
            Kit.Interruptor(op, "Pausar a indexação de pesquisa", c.JogoPausarIndexacao, "O Windows para de organizar a busca de arquivos enquanto você joga. Alivia o disco.", v => { c.JogoPausarIndexacao = v; Config.Salvar(); });
            Kit.Interruptor(op, "Atalho Ctrl + Alt + J", c.JogoAtalho, "Liga e desliga de qualquer lugar, até dentro do jogo, com o OmniTune aberto ou minimizado.", v =>
            {
                c.JogoAtalho = v; Config.Salvar();
                if (!ModoJogo.Atalho(v)) Raiz.Dispatcher.BeginInvoke(new Action(() => Dialogo.Aviso("Atalho ocupado", "Outro programa já usa Ctrl + Alt + J. O botão continua funcionando.")));
            });
            MontarEstado(); MontarProgramas();
            ModoJogo.Mudou += MontarEstado;
        }

        void MontarEstado()
        {
            bool on = ModoJogo.Ativo;
            titulo.Text = on ? "Modo jogo ligado" : "Modo jogo desligado";
            desc.Text = on ? "Ao desligar, o plano de energia, a indexação e os programas voltam como estavam." : "Usa o plano Desempenho Máximo, fecha os programas escolhidos e libera memória.";
            botoes.Children.Clear();
            Kit.Botao(botoes, on ? "Desligar e voltar ao normal" : "Ligar o Modo jogo", "\uE7FC", () => ModoJogo.Alternar(), "BtnDestaque");
        }

        void MontarProgramas()
        {
            while (programas.Children.Count > 1) programas.Children.RemoveAt(1);
            var l = Config.Atual.JogoProgramas;
            programas.Children.Add(Kit.Texto(l.Count == 0 ? "Nenhum escolhido. Navegador, Discord e atualizadores são bons candidatos." : "Cada um recebe o pedido de fechar, como no X da janela. Se perguntar se quer salvar, fica aberto.", "TextoSec", 12.5));
            foreach (var x in l.ToList())
            {
                var p = x;
                var g = new Grid { Margin = new Thickness(2, 8, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var sp = new StackPanel();
                sp.Children.Add(Kit.Texto(p.Nome, "Texto", 13, true));
                sp.Children.Add(Kit.Texto(p.Caminho, "TextoSec", 11.5, false, false));
                g.Children.Add(sp);
                var b = Kit.Botao(null, "Tirar", null, () => { Config.Atual.JogoProgramas.Remove(p); Config.Salvar(); MontarProgramas(); });
                b.Height = 30; b.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(b, 1); g.Children.Add(b);
                programas.Children.Add(g);
            }
            var bt = Kit.Linha(programas, 14); bt.Margin = new Thickness(0, 14, 0, -8);
            Kit.Botao(bt, "Escolher entre os abertos", "\uE710", Escolher);
        }

        void Escolher()
        {
            Tarefa.Rodar<List<ProgramaJogo>>(null, t => ModoJogo.Abertos(), l =>
            {
                while (programas.Children.Count > 1) programas.Children.RemoveAt(1);
                programas.Children.Add(Kit.Texto("Marque os que devem fechar quando o Modo jogo ligar. Nada é fechado agora.", "TextoSec", 12.5));
                var ja = Config.Atual.JogoProgramas; var marcas = new Dictionary<CheckBox, ProgramaJogo>();
                foreach (var p in l)
                {
                    var sp = new StackPanel();
                    sp.Children.Add(Kit.Texto(p.Nome, "Texto", 13, true));
                    sp.Children.Add(Kit.Texto(p.Caminho, "TextoSec", 11.5, false, false));
                    var c = new CheckBox { Style = Kit.S("Marcavel"), Content = sp, Margin = new Thickness(-8, 0, -8, 0), IsChecked = ja.Any(x => x.Caminho.Equals(p.Caminho, StringComparison.OrdinalIgnoreCase)) };
                    System.Windows.Automation.AutomationProperties.SetName(c, p.Nome);
                    marcas[c] = p; programas.Children.Add(c);
                }
                var bt = Kit.Linha(programas, 14); bt.Margin = new Thickness(0, 14, 0, -8);
                Kit.Botao(bt, "Guardar a lista", "\uE73E", () =>
                {
                    // Os escolhidos antes que não estão abertos agora continuam na lista
                    var fora = ja.Where(x => !l.Any(y => y.Caminho.Equals(x.Caminho, StringComparison.OrdinalIgnoreCase)));
                    Config.Atual.JogoProgramas = fora.Concat(marcas.Where(m => m.Key.IsChecked == true).Select(m => m.Value)).ToList();
                    Config.Salvar(); MontarProgramas();
                }, "BtnDestaque");
                Kit.Botao(bt, "Cancelar", null, MontarProgramas);
            }, e => Dialogo.Aviso("Não foi possível listar os programas", e.Message));
        }
    }
}
