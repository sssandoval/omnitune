using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Xml;
using Microsoft.Win32;

namespace OmniTune
{
    public class ItemInicio
    {
        public string Nome = "", Editor = "", Comando = "", Exe = "", Origem = "", Impacto = "", Nota = "", Cuidado = "";
        public bool Ligado;
        public Valor Chave;      // onde fica o liga/desliga
    }

    // O que abre com o Windows. Ligar e desligar usa o mesmo lugar do Gerenciador de Tarefas; a entrada nunca é apagada.
    public static class Inicializacao
    {
        public static string Base = @"SOFTWARE\Microsoft\Windows\CurrentVersion";   // os testes apontam para uma chave falsa

        public static List<ItemInicio> Ler()
        {
            var l = new List<ItemInicio>();
            string aprovado = @"\" + Base + @"\Explorer\StartupApproved\";
            DoRegistro(l, RegistryHive.CurrentUser, Base + @"\Run", "HKCU" + aprovado + "Run", "Sua conta");
            DoRegistro(l, RegistryHive.LocalMachine, Base + @"\Run", "HKLM" + aprovado + "Run", "Todas as contas");
            DoRegistro(l, RegistryHive.LocalMachine, Base.Replace(@"SOFTWARE\", @"SOFTWARE\WOW6432Node\") + @"\Run", "HKLM" + aprovado + "Run32", "Todas as contas");
            DaPasta(l, Environment.SpecialFolder.Startup, "HKCU" + aprovado + "StartupFolder", "Pasta Inicializar");
            DaPasta(l, Environment.SpecialFolder.CommonStartup, "HKLM" + aprovado + "StartupFolder", "Pasta Inicializar (todas as contas)");
            foreach (var t in Agendador.DeLogon())
                l.Add(new ItemInicio { Nome = t.Nome, Comando = t.Comando, Editor = t.Autor.EndsWith(Environment.UserName, StringComparison.OrdinalIgnoreCase) ? "" : t.Autor, Origem = "Tarefa agendada", Ligado = t.Ligada, Chave = Valor.De("tarefa", t.Caminho, "") });
            var medidas = Medidas();
            foreach (var i in l) Completar(i, medidas);
            return l.OrderByDescending(i => i.Ligado).ThenBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void DoRegistro(List<ItemInicio> l, RegistryHive raiz, string chave, string aprovado, string origem)
        {
            using (var b = RegistryKey.OpenBaseKey(raiz, RegistryView.Registry64))
            using (var k = b.OpenSubKey(chave))
            {
                if (k == null) return;
                foreach (var n in k.GetValueNames())
                {
                    var cmd = k.GetValue(n) as string;
                    if (n != "" && !string.IsNullOrWhiteSpace(cmd)) l.Add(new ItemInicio { Nome = n, Comando = cmd, Origem = origem, Ligado = EstaLigado(aprovado, n), Chave = Valor.Reg(aprovado, n, new byte[0]) });
                }
            }
        }

        static void DaPasta(List<ItemInicio> l, Environment.SpecialFolder qual, string aprovado, string origem)
        {
            var p = Environment.GetFolderPath(qual);
            if (p == "" || !Directory.Exists(p)) return;
            foreach (var f in Directory.GetFiles(p))
            {
                var n = Path.GetFileName(f);
                if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var i = new ItemInicio { Nome = Path.GetFileNameWithoutExtension(f), Comando = "\"" + f + "\"", Origem = origem, Ligado = EstaLigado(aprovado, n), Chave = Valor.Reg(aprovado, n, new byte[0]) };
                if (n.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic a = sh.CreateShortcut(f); i.Comando = "\"" + (string)a.TargetPath + "\" " + (string)a.Arguments; } catch { }
                l.Add(i);
            }
        }

        // Primeiro byte: par = ligado (02, 06), ímpar = desligado (03). Sem valor = ligado.
        static bool EstaLigado(string chave, string nome)
        {
            var b = Valor.LerReg(chave, nome) as byte[];
            return b == null || b.Length == 0 || (b[0] & 1) == 0;
        }

        public static string ExeDe(string comando)
        {
            var c = Environment.ExpandEnvironmentVariables(comando ?? "").Trim();
            if (c.StartsWith("\"")) { int f = c.IndexOf('"', 1); return f > 1 ? c.Substring(1, f - 1) : ""; }
            var m = Regex.Match(c, @"^(.+?\.(exe|cmd|bat|vbs|com))(\s|$)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : c.Split(' ')[0];
        }

        static void Completar(ItemInicio i, Dictionary<string, string> medidas)
        {
            i.Exe = ExeDe(i.Comando);
            try
            {
                if (i.Exe != "" && Path.IsPathRooted(i.Exe))
                {
                    if (!File.Exists(i.Exe)) i.Nota = "O programa não existe mais neste PC.";
                    else { var v = FileVersionInfo.GetVersionInfo(i.Exe); if (!string.IsNullOrWhiteSpace(v.CompanyName)) i.Editor = v.CompanyName.Trim(); }
                }
            }
            catch { }
            string imp;
            i.Impacto = medidas.TryGetValue(Path.GetFileName(i.Exe).ToLowerInvariant(), out imp) ? imp : "Não medido";
            var tudo = (i.Nome + " " + i.Comando).ToLowerInvariant();
            if (tudo.Contains("vanguard") || tudo.Contains("vgtray")) i.Cuidado = "É o antitrapaça da Riot. Sem ele, Valorant e LoL só abrem depois de ligar de novo e reiniciar.";
            else if (tudo.Contains("securityhealth")) i.Cuidado = "É o ícone da Segurança do Windows. A proteção continua, mas você deixa de ver os avisos.";
        }

        // O próprio Windows mede o que cada programa gasta ao ligar. Mesmos limites do Gerenciador de Tarefas.
        static Dictionary<string, string> Medidas()
        {
            var d = new Dictionary<string, string>();
            try
            {
                string sid; using (var id = WindowsIdentity.GetCurrent()) sid = id.User.Value;
                var f = new DirectoryInfo(Path.Combine(Locais.Windows, @"System32\wdi\LogFiles\StartupInfo")).GetFiles(sid + "_StartupInfo*.xml").OrderByDescending(x => x.LastWriteTime).FirstOrDefault();
                if (f == null) return d;
                var x2 = new XmlDocument { XmlResolver = null }; x2.Load(f.FullName);
                foreach (XmlElement p in x2.GetElementsByTagName("Process"))
                {
                    double disco = Soma(p, "DiskUsage") / 1024.0 / 1024, cpu = Soma(p, "CpuUsage") / 1000.0;   // MB e ms
                    var n = Path.GetFileName(p.GetAttribute("Name")).ToLowerInvariant();
                    var i = cpu > 1000 || disco > 3 ? "Alto" : cpu > 300 || disco > 0.3 ? "Médio" : "Baixo";
                    string ja; if (!d.TryGetValue(n, out ja) || i == "Alto" || ja == "Baixo") d[n] = i;
                }
            }
            catch (Exception ex) { App.Log("Impacto na inicialização: " + ex.Message); }
            return d;
        }
        static double Soma(XmlElement p, string nome)
        {
            double t = 0, v;
            foreach (XmlNode n in p.GetElementsByTagName(nome)) if (double.TryParse(n.InnerText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v)) t += v;
            return t;
        }

        public static string Definir(ItemInicio i, bool ligar)
        {
            Valor novo;
            if (i.Chave.Tipo == "tarefa") novo = Valor.De("tarefa", i.Chave.Alvo, ligar ? "1" : "0");
            else
            {
                var b = new byte[12];
                b[0] = (byte)(ligar ? 2 : 3);
                if (!ligar) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(b, 4);   // o Windows guarda quando foi desligado
                novo = Valor.Reg(i.Chave.Alvo, i.Chave.Nome, b);
            }
            return Ajustes.Mudar("inicio", "inicio:" + i.Chave.Alvo + "\\" + i.Chave.Nome, (ligar ? "Abrir com o Windows: " : "Não abrir com o Windows: ") + i.Nome, new List<Valor> { novo });
        }
    }

    public class PaginaInicializacao
    {
        public readonly FrameworkElement Raiz;
        readonly StackPanel lista;
        readonly TextBlock resumo;
        bool lendo;

        public PaginaInicializacao(Area a)
        {
            StackPanel corpo;
            Raiz = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));
            var topo = Kit.Cartao(corpo);
            resumo = Kit.Add(topo, Kit.Texto("Lendo o que abre com o Windows...", "Texto", 16, true));
            var t = Kit.Add(topo, Kit.Texto("Desligar não remove o programa: ele só deixa de abrir sozinho. É o mesmo liga e desliga do Gerenciador de Tarefas.", "TextoSec", 12.5));
            t.Margin = new Thickness(0, 3, 0, 0);
            lista = Kit.Cartao(corpo, "Programas");
            Raiz.Loaded += (s, e) => Ler();
            Historico.Mudou += () => { if (Raiz.IsLoaded) Ler(); };
        }

        void Ler()
        {
            if (lendo) return;
            lendo = true;
            Tarefa.Rodar<List<ItemInicio>>(null, t => Inicializacao.Ler(), l => { lendo = false; Montar(l); }, e => { lendo = false; resumo.Text = "Não foi possível ler: " + e.Message; });
        }

        void Montar(List<ItemInicio> l)
        {
            while (lista.Children.Count > 1) lista.Children.RemoveAt(1);
            int n = l.Count(i => i.Ligado);
            resumo.Text = n + (n == 1 ? " programa abre" : " programas abrem") + " com o Windows, " + (l.Count - n) + " desligados";
            if (l.Count == 0) lista.Children.Add(Kit.Texto("Nenhum programa abre com o Windows.", "TextoSec"));
            foreach (var x in l)
            {
                var i = x;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                var sp = new StackPanel();
                sp.Children.Add(Kit.Texto(i.Nome, i.Ligado ? "Texto" : "TextoSec", 13.5, true));
                sp.Children.Add(Kit.Texto((i.Editor == "" ? "Editor desconhecido" : i.Editor) + " · " + i.Origem, "TextoSec", 12));
                var aviso = i.Nota != "" ? i.Nota : i.Cuidado;
                if (aviso != "") sp.Children.Add(Kit.Texto(aviso, "Amarelo", 12));
                g.Children.Add(sp);
                var im = Kit.Texto(i.Impacto == "Não medido" ? i.Impacto : "Impacto " + i.Impacto.ToLowerInvariant(), i.Impacto == "Alto" ? "Vermelho" : i.Impacto == "Médio" ? "Amarelo" : "TextoSec", 12);
                im.VerticalAlignment = VerticalAlignment.Center; im.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(im, 1); g.Children.Add(im);
                var c = new CheckBox { Style = Kit.S("Interruptor"), Content = g, IsChecked = i.Ligado, Margin = new Thickness(-8, 0, -8, 0), ToolTip = i.Comando };
                System.Windows.Automation.AutomationProperties.SetName(c, i.Nome);
                c.Checked += (s, e) => Mudar(i, true);
                c.Unchecked += (s, e) => Mudar(i, false);
                lista.Children.Add(c);
            }
        }

        // Espera o clique terminar, porque pode abrir um diálogo
        void Mudar(ItemInicio i, bool ligar)
        {
            Raiz.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!ligar && i.Cuidado != "" && !Dialogo.Mostrar("Desligar " + i.Nome + "?", i.Cuidado, "aviso", "Desligar", "Manter ligado")) { Ler(); return; }
                Tarefa.Rodar<string>(null, t => Inicializacao.Definir(i, ligar), r =>
                {
                    Principal.Atual.Avisar(App.Simular ? "Simulação: " + i.Nome + " não foi mudado" : i.Nome + (ligar ? " vai abrir com o Windows" : " não abre mais com o Windows"));
                    Ler();
                }, e => { Dialogo.Aviso("Não foi possível mudar " + i.Nome, e.Message); Ler(); });
            }));
        }
    }
}
