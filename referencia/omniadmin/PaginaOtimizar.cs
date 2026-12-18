using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace OmniAdmin
{
    // ---------------------------------------------------------------- motor do OmniTune (PowerShell como administrador)
    public static class Otimizador
    {
        public class Ajuste { public string Id, Grupo, Nome, Desc; public bool Explorer, TemDesfazer; public CheckBox Check; }
        public class AppWinget { public string Categoria, Nome, Id, Desc, Fonte; public CheckBox Check; public Border Selo; }
        public class Item { public string Nome, Desc; public bool Explorer; public CheckBox Check; }

        public static readonly List<Ajuste> Ajustes = new List<Ajuste>();
        public static readonly List<AppWinget> Catalogo = new List<AppWinget>();
        public static readonly List<Item> Preferencias = new List<Item>();
        public static readonly List<Item> Recursos = new List<Item>();
        public static readonly List<Item> Correcoes = new List<Item>();
        public static readonly Dictionary<string, string[]> Presets = new Dictionary<string, string[]>();
        static bool carregado;

        public static void Carregar()
        {
            if (carregado) return;
            carregado = true;
            foreach (var l in Ui.Texto("ps/omnitune.txt").Split('\n'))
            {
                var p = l.TrimEnd('\r').Split('|');
                if (p.Length < 2) continue;
                switch (p[0])
                {
                    case "A": Ajustes.Add(new Ajuste { Id = p[1], Grupo = p[2], Nome = p[3], Desc = p[4], Explorer = p[5] == "true", TemDesfazer = p[6] == "1" }); break;
                    case "P": Presets[p[1]] = p[2].Split(','); break;
                    case "F": Preferencias.Add(new Item { Nome = p[1], Desc = p[2], Explorer = p[3] == "true" }); break;
                    case "R": Recursos.Add(new Item { Nome = p[1], Desc = p[2] }); break;
                    case "C": Correcoes.Add(new Item { Nome = p[1], Desc = p[2] }); break;
                    case "W": Catalogo.Add(new AppWinget { Categoria = p[1], Nome = p[2], Id = p[3], Desc = p[4], Fonte = p.Length > 5 ? p[5] : "" }); break;
                }
            }
        }

        public static string Winget()
        {
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { var x = Path.Combine(d.Trim(), "winget.exe"); if (d.Trim() != "" && File.Exists(x)) return x; } catch { }
            var alt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
            if (File.Exists(alt)) return alt;
            try
            {
                var pf = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                var dir = new DirectoryInfo(Path.Combine(pf, "WindowsApps")).GetDirectories("Microsoft.DesktopAppInstaller_*_x64__8wekyb3d8bbwe").OrderByDescending(x => x.Name).FirstOrDefault();
                if (dir != null && File.Exists(Path.Combine(dir.FullName, "winget.exe"))) return Path.Combine(dir.FullName, "winget.exe");
            }
            catch { }
            return null;
        }

        public static bool Ocupado { get; private set; }
        public static string Titulo { get; private set; }

        // Roda uma tarefa do motor. O registro recebe as linhas em tempo real; "fim" recebe os dados devolvidos.
        public static void Rodar(string titulo, string tarefa, Dictionary<string, object> dados, bool admin, Registro reg, Action<Dictionary<string, object>> fim = null)
        {
            if (Ocupado) { Dialogo.Aviso("Aguarde", "Ainda estou terminando: " + Titulo + ". Espere acabar para começar outra tarefa."); return; }
            var pasta = Path.Combine(App.PastaDados, "OmniTune");
            string motor, arqDados, arqLog;
            try
            {
                Directory.CreateDirectory(pasta);
                motor = Path.Combine(pasta, "motor.ps1");
                File.WriteAllText(motor, Ui.Texto("ps/omnitune.ps1"), new UTF8Encoding(true));
                var id = Guid.NewGuid().ToString("N").Substring(0, 8);
                arqDados = Path.Combine(pasta, "dados_" + id + ".json");
                arqLog = Path.Combine(pasta, "log_" + id + ".txt");
                File.WriteAllText(arqDados, new JavaScriptSerializer().Serialize(dados ?? new Dictionary<string, object>()), new UTF8Encoding(false));
                File.WriteAllText(arqLog, "", new UTF8Encoding(false));
            }
            catch (Exception ex) { Dialogo.Aviso("Otimizar", "Não foi possível preparar a tarefa: " + ex.Message); return; }
            var ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32", @"WindowsPowerShell\v1.0\powershell.exe");
            var args = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + motor + "\" -Tarefa " + tarefa + " -ArquivoDados \"" + arqDados + "\" -ArquivoLog \"" + arqLog + "\"";
            Process proc;
            try
            {
                var psi = new ProcessStartInfo(ps, args) { WindowStyle = ProcessWindowStyle.Hidden };
                if (admin) { psi.UseShellExecute = true; psi.Verb = "runas"; }
                else { psi.UseShellExecute = false; psi.CreateNoWindow = true; }
                proc = Process.Start(psi);
            }
            catch (Win32Exception) { if (reg != null) reg.Aviso("Pedido de administrador recusado. Nada foi alterado."); return; }
            catch (Exception ex) { if (reg != null) reg.Erro("Não foi possível iniciar: " + ex.Message); return; }
            Ocupado = true; Titulo = titulo;
            if (reg != null) reg.Linha("===== " + titulo + " =====", "titulo");
            var ini = DateTime.Now;
            long pos = 0;
            var resto = "";
            var saida = new Dictionary<string, object>();
            bool terminou = false;
            var tm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            Action ler = () =>
            {
                try
                {
                    using (var fs = new FileStream(arqLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        if (fs.Length <= pos) return;
                        fs.Seek(pos, SeekOrigin.Begin);
                        var buf = new byte[fs.Length - pos];
                        int n = fs.Read(buf, 0, buf.Length);
                        pos += n;
                        var txt = resto + Encoding.UTF8.GetString(buf, 0, n);
                        var partes = txt.Split('\n');
                        resto = partes[partes.Length - 1];
                        for (int i = 0; i < partes.Length - 1; i++)
                        {
                            var l = partes[i].TrimEnd('\r').TrimStart('\uFEFF');
                            var semHora = System.Text.RegularExpressions.Regex.Replace(l, @"^\[\d\d:\d\d:\d\d\]\s*", "");
                            if (semHora.StartsWith("##DADO "))
                            {
                                var kv = semHora.Substring(7); var k = kv.IndexOf('=');
                                if (k > 0) try { saida[kv.Substring(0, k)] = new JavaScriptSerializer().DeserializeObject(kv.Substring(k + 1)); } catch { }
                                continue;
                            }
                            if (semHora == "##FIM") { terminou = true; continue; }
                            if (reg == null) continue;
                            if (semHora.StartsWith("ERRO") || semHora.Contains("FALHOU")) reg.Erro(semHora.Trim());
                            else if (semHora.Trim() == "OK") reg.Ok("OK");
                            else if (semHora.StartsWith("> ")) reg.Linha(semHora.Substring(2), "titulo");
                            else reg.Linha(l, "fraco");
                        }
                    }
                }
                catch { }
            };
            tm.Tick += (s, e) =>
            {
                ler();
                bool saiu; try { saiu = proc == null || proc.HasExited; } catch { saiu = true; }
                if (!terminou && !saiu) return;
                if (!terminou) { System.Threading.Thread.Sleep(200); ler(); }
                tm.Stop();
                Ocupado = false;
                if (reg != null) reg.Linha("===== Concluído: " + titulo + " (" + (int)(DateTime.Now - ini).TotalSeconds + " s) =====", "ok");
                try { File.Delete(arqDados); File.Delete(arqLog); } catch { }
                if (reg != null) Kit.Avisar("Concluído: " + titulo);
                if (fim != null) try { fim(saida); } catch (Exception ex) { App.Log(ex.ToString()); }
            };
            tm.Start();
        }
    }

    // ================================================================ OTIMIZAR ESTE PC
    public class PaginaOtimizar : IPagina
    {
        public FrameworkElement Raiz { get; private set; }
        readonly Registro reg;
        readonly Dictionary<string, FrameworkElement> abas = new Dictionary<string, FrameworkElement>();
        string winget;
        bool prefsLidas, atualizandoPref;
        TextBlock lblApps, lblAjustes;

        public PaginaOtimizar(string titulo, string glifo, string cor)
        {
            Otimizador.Carregar();
            winget = Otimizador.Winget();
            StackPanel corpo;
            var sv = Kit.Rolagem(out corpo, 1180);
            Raiz = sv;
            corpo.Children.Add(Kit.Cabecalho(titulo, "As funções do OmniTune para este computador: programas pelo winget, ajustes, correções e Windows Update. Pede administrador ao aplicar.", glifo, cor));
            var host = new Grid();
            Kit.Opcoes(corpo, null, new[] { new[] { "inst", "Instalar programas" }, new[] { "aj", "Ajustes" }, new[] { "conf", "Configurar" }, new[] { "upd", "Atualizações" } }, "inst", Mostrar);
            ((FrameworkElement)corpo.Children[corpo.Children.Count - 1]).Margin = new Thickness(0, 0, 0, 14);
            corpo.Children.Add(host);
            var cr = Kit.Cartao(corpo, "Registro");
            reg = new Registro(cr, 220, "O que for feito aparece aqui.");
            reg.Raiz.Margin = new Thickness(0);
            abas["inst"] = Instalar(); abas["aj"] = AjustesUi(); abas["conf"] = Configurar(); abas["upd"] = Atualizacoes();
            foreach (var a in abas.Values) { host.Children.Add(a); a.Visibility = Visibility.Collapsed; }
            Mostrar("inst");
        }

        void Mostrar(string id)
        {
            foreach (var kv in abas) kv.Value.Visibility = kv.Key == id ? Visibility.Visible : Visibility.Collapsed;
            if (id == "aj" && !prefsLidas) LerPreferencias();
        }

        static StackPanel Conteudo(string titulo, string desc, string selo = null)
        {
            var sp = new StackPanel();
            var l1 = new StackPanel { Orientation = Orientation.Horizontal };
            l1.Children.Add(Kit.Texto(titulo, "Texto", 13, true, false));
            if (!string.IsNullOrEmpty(selo))
            {
                var b = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                b.SetResourceReference(Border.BackgroundProperty, "AmareloSuave");
                b.Child = Kit.Texto(selo, "Amarelo", 10);
                l1.Children.Add(b);
            }
            sp.Children.Add(l1);
            var d = Kit.Texto(desc, "TextoSec", 11.5); d.Margin = new Thickness(0, 2, 0, 0);
            sp.Children.Add(d);
            return sp;
        }

        // ---------------------------------------------------------------- INSTALAR
        FrameworkElement Instalar()
        {
            var sp = new StackPanel();
            if (winget == null)
            {
                var av = Kit.Cartao(sp, "winget não encontrado", "Instale o \"Instalador de Aplicativo\" pela Microsoft Store e abra o OmniAdmin de novo.");
                Kit.Botao(Kit.Linha(av, 0), "Abrir na Microsoft Store", "\uE719", () => Ui.Abrir("ms-windows-store://pdp/?productid=9NBLGGH4NNS1"));
            }
            var c = Kit.Cartao(sp, null);
            var g = Kit.Colunas(c, 320, 0);
            var busca = Kit.Campo(Kit.Coluna(g, 0), null, "", "Procurar programa...");
            lblApps = Kit.Texto("Nenhum selecionado", "TextoSec", 12); lblApps.VerticalAlignment = VerticalAlignment.Center;
            var col = Kit.Coluna(g, 1, 0); col.Children.Add(lblApps); col.VerticalAlignment = VerticalAlignment.Center;
            var l = Kit.Linha(c, 12);
            Kit.Botao(l, "Instalar marcados", "\uE896", () => Winget("install", "Instalando"), "BtnDestaque");
            Kit.Botao(l, "Desinstalar marcados", "\uE74D", () => Winget("uninstall", "Desinstalando"));
            Kit.Botao(l, "Atualizar todos os programas", "\uE895", () => { if (!Pronto()) return; Otimizador.Rodar("Atualizando todos os programas", "wingetTudo", new Dictionary<string, object> { { "Winget", winget } }, true, reg, d => VerInstalados()); });
            Kit.Botao(l, "Ver o que já está instalado", "\uE73E", VerInstalados);
            Kit.Botao(l, "Limpar seleção", "\uE894", () => { foreach (var a in Otimizador.Catalogo) a.Check.IsChecked = false; });
            var grupos = new List<Tuple<string, TextBlock, WrapPanel>>();
            foreach (var cat in Otimizador.Catalogo.Select(a => a.Categoria).Distinct())
            {
                var t = new TextBlock { Text = cat.ToUpperInvariant(), Style = Kit.S("Secao"), Margin = new Thickness(2, 8, 0, 10) };
                var wp = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                sp.Children.Add(t); sp.Children.Add(wp);
                grupos.Add(Tuple.Create(cat, t, wp));
                foreach (var a in Otimizador.Catalogo.Where(x => x.Categoria == cat))
                {
                    var b = new Border { Style = Kit.S("Cartao"), Width = 272, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(10, 4, 10, 4) };
                    var cb = new CheckBox { Style = Kit.S("Interruptor"), ToolTip = a.Nome + "\n" + a.Desc + "\nwinget: " + a.Id };
                    var cont = Conteudo(a.Nome, a.Desc);
                    var selo = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
                    selo.SetResourceReference(Border.BackgroundProperty, "DestaqueSuave");
                    selo.Child = Kit.Texto("instalado", "Destaque", 10);
                    cont.Children.Add(selo);
                    cb.Content = cont;
                    cb.Checked += (s, e) => ContarApps(); cb.Unchecked += (s, e) => ContarApps();
                    b.Child = cb;
                    wp.Children.Add(b);
                    a.Check = cb; a.Selo = selo;
                }
            }
            busca.TextChanged += (s, e) =>
            {
                var t = busca.Text.Trim();
                foreach (var gr in grupos)
                {
                    int vis = 0;
                    foreach (var a in Otimizador.Catalogo.Where(x => x.Categoria == gr.Item1))
                    {
                        bool ok = t == "" || (a.Nome + " " + a.Desc + " " + a.Id).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0;
                        ((FrameworkElement)a.Check.Parent).Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
                        if (ok) vis++;
                    }
                    gr.Item2.Visibility = gr.Item3.Visibility = vis > 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            };
            return sp;
        }

        void ContarApps()
        {
            int n = Otimizador.Catalogo.Count(a => a.Check.IsChecked == true);
            lblApps.Text = n == 0 ? "Nenhum selecionado" : n == 1 ? "1 selecionado" : n + " selecionados";
        }

        bool Pronto()
        {
            if (winget != null) return true;
            Dialogo.Aviso("winget não encontrado", "Instale o \"Instalador de Aplicativo\" pela Microsoft Store e abra o OmniAdmin de novo.");
            return false;
        }

        void Winget(string comando, string verbo)
        {
            if (!Pronto()) return;
            var apps = Otimizador.Catalogo.Where(a => a.Check.IsChecked == true).ToList();
            if (apps.Count == 0) { Dialogo.Mostrar("Nada selecionado", "Marque pelo menos um programa na lista."); return; }
            if (comando == "uninstall" && !Dialogo.Mostrar("Desinstalar programas?", "Os programas abaixo serão desinstalados:\n\n" + string.Join(", ", apps.Take(12).Select(a => a.Nome)) + (apps.Count > 12 ? " e mais " + (apps.Count - 12) : ""), "perigo", "Desinstalar", "Cancelar")) return;
            var lista = apps.Select(a => (object)new Dictionary<string, object> { { "Nome", a.Nome }, { "Id", a.Id }, { "Fonte", a.Fonte } }).ToList();
            Otimizador.Rodar(verbo + " " + apps.Count + " programa(s)", "winget", new Dictionary<string, object> { { "Apps", lista }, { "Comando", comando }, { "Verbo", verbo }, { "Winget", winget } }, true, reg, d =>
            {
                object ok, fal; d.TryGetValue("Ok", out ok); d.TryGetValue("Falhas", out fal);
                var falhas = (fal as object[] ?? new object[0]).Select(x => Convert.ToString(x)).ToList();
                if (fal is string) falhas = new List<string> { (string)fal };
                if (falhas.Count == 0) Dialogo.Mostrar("Pronto", ok + " programa(s) concluído(s) com sucesso.", "ok");
                else Dialogo.Mostrar("Concluído com falhas", ok + " concluído(s). Não deu certo:\n\n" + string.Join(", ", falhas) + "\n\nVeja os detalhes no registro.", "aviso");
                VerInstalados();
            });
        }

        void VerInstalados()
        {
            if (winget == null || Otimizador.Ocupado) return;
            Otimizador.Rodar("Verificando programas instalados", "instalados", new Dictionary<string, object> { { "Winget", winget } }, false, reg, d =>
            {
                object o; d.TryGetValue("Ids", out o);
                var ids = new HashSet<string>((o as object[] ?? new object[0]).Select(x => Convert.ToString(x)), StringComparer.OrdinalIgnoreCase);
                int n = 0;
                foreach (var a in Otimizador.Catalogo) { bool tem = ids.Contains(a.Id); a.Selo.Visibility = tem ? Visibility.Visible : Visibility.Collapsed; if (tem) n++; }
                reg.Info(n + " programa(s) da lista já estão instalados");
            });
        }

        // ---------------------------------------------------------------- AJUSTES
        FrameworkElement AjustesUi()
        {
            var sp = new StackPanel();
            var c = Kit.Cartao(sp, null);
            var l = Kit.Linha(c, 0);
            Kit.Botao(l, "Aplicar marcados", "\uE73E", () => Ajustar(false), "BtnDestaque");
            Kit.Botao(l, "Desfazer marcados", "\uE7A7", () => Ajustar(true));
            Kit.Botao(l, "Seleção: Padrão", null, () => Preset("PresetPadrao")).ToolTip = "O conjunto recomendado para a maioria dos PCs";
            Kit.Botao(l, "Seleção: Mínimo", null, () => Preset("PresetMinimo")).ToolTip = "Só o essencial de privacidade e limpeza";
            Kit.Botao(l, "Limpar seleção", "\uE894", () => Preset(null));
            lblAjustes = Kit.Texto("Nenhum ajuste marcado", "TextoSec", 12); c.Children.Add(lblAjustes);
            foreach (var grupo in Otimizador.Ajustes.Select(a => a.Grupo).Distinct())
            {
                var cg = Kit.Cartao(sp, grupo, grupo == "Avançados" ? "Mudanças maiores. Leia a descrição antes de aplicar." : null);
                var g = Kit.Colunas(cg, 0, 0);
                var cols = new[] { Kit.Coluna(g, 0), Kit.Coluna(g, 1, 0) };
                int i = 0;
                foreach (var a in Otimizador.Ajustes.Where(x => x.Grupo == grupo))
                {
                    var cb = new CheckBox { Style = Kit.S("Interruptor"), Content = Conteudo(a.Nome, a.Desc, a.TemDesfazer ? null : "sem desfazer"), Margin = new Thickness(-8, 0, 0, 4) };
                    cb.Checked += (s, e) => ContarAjustes(); cb.Unchecked += (s, e) => ContarAjustes();
                    cols[i++ % 2].Children.Add(cb);
                    a.Check = cb;
                }
            }
            var cp = Kit.Cartao(sp, "Preferências", "Aplicam na hora. Algumas pedem para reiniciar o Explorer.");
            var gp = Kit.Colunas(cp, 0, 0);
            var colsP = new[] { Kit.Coluna(gp, 0), Kit.Coluna(gp, 1, 0) };
            int j = 0;
            for (int k = 0; k < Otimizador.Preferencias.Count; k++)
            {
                var pf = Otimizador.Preferencias[k]; int idx = k;
                var cb = new CheckBox { Style = Kit.S("Interruptor"), Content = Conteudo(pf.Nome, pf.Desc), Margin = new Thickness(-8, 0, 0, 4), IsEnabled = false };
                cb.Click += (s, e) =>
                {
                    if (atualizandoPref) return;
                    bool ligar = cb.IsChecked == true;
                    // HKCU não precisa de administrador; HKLM/HKEY_USERS sim (tenta sem e, se falhar, pede)
                    bool admin = pf.Nome.Contains("NumLock") || pf.Nome.Contains("detalhada");
                    Otimizador.Rodar("Preferência: " + pf.Nome, "pref", new Dictionary<string, object> { { "Indice", idx }, { "Ligar", ligar } }, admin, reg, d =>
                    {
                        if (pf.Explorer) reg.Info("Clique em \"Reiniciar o Explorer\" para ver a mudança.");
                        LerPreferencias();
                    });
                };
                colsP[j++ % 2].Children.Add(cb);
                pf.Check = cb;
            }
            Kit.Botao(Kit.Linha(cp, 8), "Reiniciar o Explorer", "\uE72C", () => Otimizador.Rodar("Reiniciando o Explorer", "explorer", null, false, reg));
            return sp;
        }

        void ContarAjustes()
        {
            int n = Otimizador.Ajustes.Count(a => a.Check.IsChecked == true);
            lblAjustes.Text = n == 0 ? "Nenhum ajuste marcado" : n == 1 ? "1 ajuste marcado" : n + " ajustes marcados";
        }

        void Preset(string nome)
        {
            string[] ids; if (nome == null || !Otimizador.Presets.TryGetValue(nome, out ids)) ids = new string[0];
            foreach (var a in Otimizador.Ajustes) a.Check.IsChecked = ids.Contains(a.Id);
        }

        void LerPreferencias()
        {
            if (Otimizador.Ocupado) return;
            prefsLidas = true;
            Otimizador.Rodar("Lendo as preferências", "prefLer", null, false, null, d =>
            {
                object o; d.TryGetValue("Estados", out o);
                var est = o as object[];
                atualizandoPref = true;
                for (int i = 0; i < Otimizador.Preferencias.Count; i++)
                {
                    var cb = Otimizador.Preferencias[i].Check;
                    if (est != null && i < est.Length) cb.IsChecked = Convert.ToBoolean(est[i]);
                    cb.IsEnabled = true;
                }
                atualizandoPref = false;
            });
        }

        void Ajustar(bool desfazer)
        {
            var marc = Otimizador.Ajustes.Where(a => a.Check.IsChecked == true).ToList();
            if (marc.Count == 0) { Dialogo.Mostrar("Nada marcado", "Marque os ajustes que você quer " + (desfazer ? "desfazer" : "aplicar") + "."); return; }
            var ids = marc.Select(a => a.Id).ToList();
            if (desfazer)
            {
                var sem = marc.Where(a => !a.TemDesfazer).Select(a => a.Nome).ToList();
                if (sem.Count > 0 && !Dialogo.Mostrar("Alguns não têm desfazer", "Estes ajustes não podem ser desfeitos automaticamente e serão pulados:\n\n" + string.Join("\n", sem), "aviso", "Continuar", "Cancelar")) return;
                ids = marc.Where(a => a.TemDesfazer).Select(a => a.Id).ToList();
                if (ids.Count == 0) return;
            }
            else
            {
                var av = marc.Where(a => a.Grupo == "Avançados").Select(a => a.Nome).ToList();
                if (av.Count > 0 && !Dialogo.Mostrar("Ajustes avançados", "Você marcou ajustes avançados:\n\n" + string.Join("\n", av) + "\n\nDeseja continuar?", "aviso", "Aplicar", "Cancelar")) return;
            }
            Otimizador.Rodar((desfazer ? "Desfazendo " : "Aplicando ") + ids.Count + " ajuste(s)", "ajustes", new Dictionary<string, object> { { "Ids", ids }, { "Desfazer", desfazer }, { "Winget", winget ?? "" } }, true, reg, d =>
            {
                LerPreferencias();
                Dialogo.Mostrar("Ajustes concluídos", "Pronto. Alguns ajustes só valem por completo depois de reiniciar o PC. Os detalhes estão no registro.", "ok");
            });
        }

        // ---------------------------------------------------------------- CONFIGURAR
        FrameworkElement Configurar()
        {
            var sp = new StackPanel();
            var cd = Kit.Cartao(sp, "DNS", "Servidor de nomes de todas as placas de rede conectadas.");
            var dns = new[] { new[] { "Automático", "" }, new[] { "Cloudflare", "1.1.1.1,1.0.0.1" }, new[] { "Google", "8.8.8.8,8.8.4.4" }, new[] { "Quad9", "9.9.9.9,149.112.112.112" }, new[] { "AdGuard", "94.140.14.14,94.140.15.15" }, new[] { "OpenDNS", "208.67.222.222,208.67.220.220" } };
            var dnsSel = Kit.Opcoes(cd, null, dns.Select(x => new[] { x[0], x[0] }).ToArray(), "Automático");
            Kit.Botao(Kit.Linha(cd, 10), "Aplicar DNS", "\uE73E", () =>
            {
                var d = dns.First(x => x[0] == dnsSel());
                var serv = d[1] == "" ? new List<string>() : d[1].Split(',').ToList();
                Otimizador.Rodar("Configurando DNS: " + d[0], "dns", new Dictionary<string, object> { { "Servidores", serv } }, true, reg);
            }, "BtnDestaque");

            var cr = Kit.Cartao(sp, "Recursos do Windows");
            foreach (var r in Otimizador.Recursos)
            {
                var cb = new CheckBox { Style = Kit.S("Interruptor"), Content = Conteudo(r.Nome, r.Desc), Margin = new Thickness(-8, 0, 0, 4) };
                cr.Children.Add(cb); r.Check = cb;
            }
            Kit.Botao(Kit.Linha(cr, 8), "Instalar marcados", "\uE896", () =>
            {
                var idx = Otimizador.Recursos.Select((r, i) => new { r, i }).Where(x => x.r.Check.IsChecked == true).Select(x => x.i).ToList();
                if (idx.Count == 0) { Dialogo.Mostrar("Nada marcado", "Marque os recursos que você quer instalar."); return; }
                Otimizador.Rodar("Instalando " + idx.Count + " recurso(s) do Windows", "recursos", new Dictionary<string, object> { { "Indices", idx } }, true, reg, d =>
                {
                    object o; if (d.TryGetValue("Reiniciar", out o) && Convert.ToBoolean(o)) Dialogo.Mostrar("Reinicie o PC", "Os recursos foram instalados. Reinicie o PC para terminar.", "ok");
                });
            }, "BtnDestaque");

            var cc = Kit.Cartao(sp, "Correções");
            for (int k = 0; k < Otimizador.Correcoes.Count; k++)
            {
                var x = Otimizador.Correcoes[k]; int idx = k;
                var g = new Grid { Margin = new Thickness(0, 4, 0, 8) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var cont = Conteudo(x.Nome, x.Desc); cont.Margin = new Thickness(0, 0, 14, 0);
                g.Children.Add(cont);
                var b = new Button { Style = Kit.S("Btn"), Content = "Executar", Height = 34, Padding = new Thickness(16, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(b, 1);
                b.Click += (s, e) => { if (Dialogo.Mostrar(x.Nome, x.Desc + "\n\nExecutar agora?", "info", "Executar", "Cancelar")) Otimizador.Rodar(x.Nome, "correcao", new Dictionary<string, object> { { "Indice", idx }, { "Winget", winget ?? "" } }, true, reg); };
                g.Children.Add(b);
                cc.Children.Add(g);
            }

            var ce = Kit.Cartao(sp, "Plano de energia");
            var le = Kit.Linha(ce, 0);
            Kit.Botao(le, "Ativar Desempenho Máximo", "\uE945", () => Otimizador.Rodar("Ativando o plano Desempenho Máximo", "planoMax", null, true, reg), "BtnDestaque");
            Kit.Botao(le, "Voltar ao Equilibrado", "\uE7A7", () => Otimizador.Rodar("Voltando ao plano Equilibrado", "planoRemover", null, true, reg));

            var cpn = Kit.Cartao(sp, "Painéis clássicos");
            var lp = Kit.Linha(cpn, 0);
            foreach (var p in new[] { new[] { "Painel de Controle", "control.exe" }, new[] { "Conexões de rede", "ncpa.cpl" }, new[] { "Opções de energia", "powercfg.cpl" }, new[] { "Som", "mmsys.cpl" },
                                      new[] { "Propriedades do sistema", "sysdm.cpl" }, new[] { "Contas de usuário", "netplwiz.exe" }, new[] { "Programas e recursos", "appwiz.cpl" }, new[] { "Gerenciador de dispositivos", "devmgmt.msc" },
                                      new[] { "Serviços", "services.msc" }, new[] { "Gerenciamento do computador", "compmgmt.msc" }, new[] { "Gerenciamento de disco", "diskmgmt.msc" }, new[] { "Editor do Registro", "regedit.exe" } })
            {
                var arq = p[1];
                Kit.Botao(lp, p[0], null, () => { try { Process.Start(new ProcessStartInfo(arq) { UseShellExecute = true }); } catch (Exception ex) { Dialogo.Aviso("Não abriu", ex.Message); } });
            }
            return sp;
        }

        // ---------------------------------------------------------------- ATUALIZAÇÕES
        FrameworkElement Atualizacoes()
        {
            var sp = new StackPanel();
            Action<string, string, string, string, string, string, string, string> opcao = (tit, desc, botao, estilo, tarefa, titTarefa, confTit, confTxt) =>
            {
                var c = Kit.Cartao(sp, tit, desc);
                Kit.Botao(Kit.Linha(c, 4), botao, null, () =>
                {
                    if (Dialogo.Mostrar(confTit, confTxt, estilo == "BtnPerigo" ? "perigo" : "info", botao, "Cancelar")) Otimizador.Rodar(titTarefa, tarefa, null, true, reg);
                }, estilo);
            };
            opcao("Padrão", "O Windows Update baixa e instala tudo sozinho, inclusive drivers e versões novas do Windows.", "Usar o padrão", "Btn", "updPadrao", "Windows Update: padrão",
                  "Voltar ao padrão?", "O Windows Update volta a baixar e instalar tudo sozinho, inclusive drivers e versões novas do Windows.");
            opcao("Só segurança (recomendado)", "Correções de segurança chegam com 4 dias de espera; versões novas do Windows ficam adiadas por 1 ano; drivers não são trocados pelo Windows Update.", "Usar só segurança", "BtnDestaque", "updSeguranca", "Windows Update: só segurança",
                  "Usar só segurança?", "Correções de segurança continuam chegando (com 4 dias de espera). As atualizações grandes do Windows ficam adiadas por 1 ano e os drivers deixam de ser trocados pelo Windows Update.");
            opcao("Desativado", "Para TODAS as atualizações, inclusive as de segurança. Use só por pouco tempo.", "Desativar", "BtnPerigo", "updDesativar", "Windows Update: desativado",
                  "Desativar o Windows Update?", "O PC vai parar de receber TODAS as atualizações, inclusive as de segurança.\n\nIsso deixa o PC vulnerável. Use só por pouco tempo e volte para 'Padrão' ou 'Só segurança' depois.");
            return sp;
        }

        public void AoMostrar() { }
    }
}
