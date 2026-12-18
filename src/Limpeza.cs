using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace OmniTune
{
    public class ItemLimpeza
    {
        public string Id, Nome, Desc, Confirmar;      // Confirmar: pergunta extra antes de limpar
        public bool Padrao;                           // já vem marcado
        public bool Agendavel;                        // entra na limpeza automática da semana
        public bool SemTamanho;                       // só dá para saber o tamanho depois
        public Func<List<Alvo>> Alvos;
        public Action<ItemLimpeza, Limpeza> AoAnalisar, AoLimpar;   // itens que não são simples pastas

        // Resultado da análise e da limpeza
        public Arquivos.Contagem Analise, Feito;
        public string Obs = "";
        public bool Falhou;
        public readonly List<Tuple<string, long>> Lugares = new List<Tuple<string, long>>();
        public bool Existe { get { return SemTamanho || (Analise != null && Analise.Arquivos > 0); } }
    }

    public class Limpeza
    {
        public readonly List<ItemLimpeza> Itens;
        public Tarefa T;
        public string ArquivoLista = "";   // relatório com cada caminho e tamanho
        StreamWriter lista;
        long total, andado; int indice, quantos;

        public Limpeza() { Itens = Catalogo(); }

        // ---------------------------------------------------------------- o que limpar
        static List<string> Perfis()
        {
            return Arquivos.Filhas(Locais.Usuarios)
                .Where(p => !new[] { "Public", "Default", "All Users", "Default User" }.Contains(Path.GetFileName(p), StringComparer.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(p, @"AppData\Local"))).ToList();
        }

        static List<Alvo> Temporarios()
        {
            var pastas = new List<string> { Locais.Temp, Path.Combine(Locais.Windows, "Temp") };
            pastas.AddRange(Perfis().Select(p => Path.Combine(p, @"AppData\Local\Temp")));
            // O que foi mexido nas últimas 24 horas fica: pode ser de um programa aberto ou de uma instalação em andamento
            return pastas.Distinct(StringComparer.OrdinalIgnoreCase).Select(p => new Alvo(p) { Idade = TimeSpan.FromHours(24) }).ToList();
        }

        static List<Alvo> Navegadores()
        {
            var l = new List<Alvo>();
            Action<string, string> junta = (pasta, prog) => { if (Directory.Exists(pasta)) l.Add(new Alvo(pasta) { Programa = prog }); };
            foreach (var u in Perfis())
            {
                string la = Path.Combine(u, @"AppData\Local"), ra = Path.Combine(u, @"AppData\Roaming");
                foreach (var n in new[] {
                    new[] { la + @"\Google\Chrome\User Data", "chrome" }, new[] { la + @"\Microsoft\Edge\User Data", "msedge" },
                    new[] { la + @"\BraveSoftware\Brave-Browser\User Data", "brave" }, new[] { la + @"\Vivaldi\User Data", "vivaldi" },
                    new[] { la + @"\Opera Software\Opera Stable", "opera" }, new[] { la + @"\Opera Software\Opera GX Stable", "opera" },
                    new[] { ra + @"\Opera Software\Opera Stable", "opera" }, new[] { ra + @"\Opera Software\Opera GX Stable", "opera" } })
                {
                    if (!Directory.Exists(n[0])) continue;
                    foreach (var c in new[] { "ShaderCache", "GrShaderCache" }) junta(Path.Combine(n[0], c), n[1]);
                    // O Opera guarda o perfil na própria pasta; os outros, em subpastas (Default, Profile 1...)
                    foreach (var perfil in new[] { n[0] }.Concat(Arquivos.Filhas(n[0])))
                        foreach (var c in new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage", @"Service Worker\ScriptCache" }) junta(Path.Combine(perfil, c), n[1]);
                }
                foreach (var ff in new[] { la + @"\Mozilla\Firefox\Profiles", ra + @"\Mozilla\Firefox\Profiles" })
                    foreach (var perfil in Arquivos.Filhas(ff))
                        foreach (var c in new[] { "cache2", "startupCache" }) junta(Path.Combine(perfil, c), "firefox");
            }
            return l;
        }

        static List<Alvo> Pastas(string raiz, params string[] nomes) { return nomes.Select(n => new Alvo(Path.Combine(raiz, n))).ToList(); }

        public static List<ItemLimpeza> Catalogo()
        {
            string w = Locais.Windows, la = Locais.Local;
            var l = new List<ItemLimpeza>();
            l.Add(new ItemLimpeza { Id = "temp", Nome = "Arquivos temporários", Padrao = true, Agendavel = true, Alvos = Temporarios,
                Desc = "Sobras de programas e instalações. O que foi mexido nas últimas 24 horas fica." });
            l.Add(new ItemLimpeza { Id = "navegadores", Nome = "Cache dos navegadores", Padrao = true, Agendavel = true, Alvos = Navegadores,
                Desc = "Cópias de páginas já visitadas. Senhas, histórico, cookies e favoritos não são tocados." });
            l.Add(new ItemLimpeza { Id = "shader", Nome = "Cache de shader da placa de vídeo", Padrao = true,
                Desc = "Ajuda quando um jogo trava ou mostra defeitos. O primeiro carregamento dos jogos fica mais lento.",
                Alvos = () => Pastas(la, "D3DSCache", @"AMD\DxCache", @"AMD\DxcCache", @"AMD\GLCache", @"AMD\VkCache", @"NVIDIA\DXCache", @"NVIDIA\GLCache")
                    .Concat(Pastas(la + "Low", @"NVIDIA\PerDriverVersion\DXCache")).ToList() });
            l.Add(new ItemLimpeza { Id = "update", Nome = "Downloads do Windows Update", Padrao = true, Agendavel = true,
                Desc = "Instaladores de atualizações já aplicadas. O Windows baixa de novo se precisar.",
                Alvos = () => Pastas(w, @"SoftwareDistribution\Download"), AoLimpar = LimparUpdate });
            l.Add(new ItemLimpeza { Id = "entrega", Nome = "Otimização de entrega", Padrao = true, Agendavel = true,
                Desc = "Partes de atualizações guardadas para enviar a outros PCs.", AoAnalisar = AnalisarEntrega, AoLimpar = LimparEntrega });
            l.Add(new ItemLimpeza { Id = "erros", Nome = "Relatórios de erro", Padrao = true, Agendavel = true,
                Desc = "Registros de programas e do Windows que travaram. Se estiver investigando um travamento, desmarque.",
                Alvos = () => Pastas(Locais.ProgramData, @"Microsoft\Windows\WER\ReportArchive", @"Microsoft\Windows\WER\ReportQueue")
                    .Concat(Pastas(la, "CrashDumps")).Concat(Pastas(w, "Minidump"))
                    .Concat(new[] { new Alvo(w) { Final = "MEMORY.DMP", Subpastas = false } }).ToList() });
            l.Add(new ItemLimpeza { Id = "miniaturas", Nome = "Miniaturas e ícones",
                Desc = "Resolve ícones e miniaturas errados. Reinicia o Explorer e fecha as pastas abertas.", AoLimpar = LimparMiniaturas,
                Alvos = () => new[] { "thumbcache_", "iconcache_" }.Select(c => new Alvo(Path.Combine(la, @"Microsoft\Windows\Explorer")) { Comeco = c, Final = ".db", Subpastas = false }).ToList() });
            // Os .log de C:\Windows\Temp já entram em "Arquivos temporários"; aqui seriam contados duas vezes
            l.Add(new ItemLimpeza { Id = "logs", Nome = "Registros antigos do Windows", Desc = "Arquivos .log de manutenção e instalação com mais de 7 dias.",
                Alvos = () => new[] { @"Logs\CBS", "Panther" }.Select(p => new Alvo(Path.Combine(w, p)) { Final = ".log", Idade = TimeSpan.FromDays(7) }).ToList() });
            l.Add(new ItemLimpeza { Id = "prefetch", Nome = "Prefetch", Desc = "O Windows recria sozinho. A primeira abertura dos programas pode ficar mais lenta.",
                Alvos = () => new List<Alvo> { new Alvo(Path.Combine(w, "Prefetch")) { Final = ".pf", Subpastas = false } } });
            l.Add(new ItemLimpeza { Id = "lixeira", Nome = "Lixeira", Desc = "Esvazia a Lixeira de todos os discos.",
                Confirmar = "Os arquivos da Lixeira serão apagados de vez. Não dá para recuperar depois.",
                AoAnalisar = (i, x) => i.Analise = Arquivos.Lixeira(), AoLimpar = (i, x) => { if (!App.Simular) Arquivos.EsvaziarLixeira(); i.Feito = i.Analise; } });
            l.Add(new ItemLimpeza { Id = "componentes", Nome = "Componentes antigos do Windows", SemTamanho = true, AoAnalisar = (i, x) => { }, AoLimpar = LimparComponentes,
                Desc = "Remove versões substituídas por atualizações. Pode demorar bastante e não dá para interromper depois que começa." });
            if (Directory.Exists(WindowsOld))
                l.Add(new ItemLimpeza { Id = "windowsold", Nome = "Instalação anterior do Windows", Desc = "A pasta Windows.old. Sem ela, não dá para voltar para a versão anterior.",
                    Confirmar = "A instalação anterior do Windows será apagada. Depois disso NÃO será possível voltar para a versão anterior.",
                    AoAnalisar = AnalisarWindowsOld, AoLimpar = LimparWindowsOld });
            return l;
        }

        static string WindowsOld { get { return Path.Combine(Locais.Disco, "Windows.old"); } }

        // ---------------------------------------------------------------- análise (só leitura)
        bool Parar() { return T.Cancelada; }

        public void Analisar()
        {
            int n = 0;
            foreach (var i in Itens)
            {
                T.Conferir();
                T.Progresso(100.0 * n++ / Itens.Count, "Analisando: " + i.Nome);
                i.Analise = new Arquivos.Contagem(); i.Feito = null; i.Obs = ""; i.Falhou = false; i.Lugares.Clear();
                try
                {
                    if (i.AoAnalisar != null) i.AoAnalisar(i, this);
                    else
                    {
                        foreach (var a in i.Alvos())
                        {
                            if (Aberto(a.Programa)) continue;   // será pulado, então não entra no total
                            var c = Arquivos.Percorrer(a, Arquivos.Modo.Contar, Parar, null, null);
                            i.Analise.Somar(c);
                            if (c.Arquivos > 0) i.Lugares.Add(Tuple.Create(a.Pasta + (a.Final == "" ? "" : @"\" + a.Comeco + (a.Final.StartsWith(".") ? "*" : "") + a.Final), c.Bytes));
                        }
                        var abertos = i.Alvos().Select(a => a.Programa).Where(Aberto).Distinct().Select(NomeNavegador).ToList();
                        if (abertos.Count > 0) i.Obs = string.Join(" e ", abertos) + (abertos.Count == 1 ? " está aberto e ficou" : " estão abertos e ficaram") + " de fora. Feche e analise de novo para incluir.";
                        else if (i.Analise.SemAcesso > 0) i.Obs = "Parte das pastas não pôde ser lida.";
                    }
                }
                catch (Exception ex) { i.Obs = "Não foi possível analisar: " + ex.Message; App.Log("Análise de " + i.Nome + ": " + ex.Message); }
                App.Log(string.Format("Análise · {0}: {1} em {2} arquivo(s)", i.Nome, Ui.Tamanho(i.Analise.Bytes), i.Analise.Arquivos));
            }
            T.Conferir();
        }

        static bool Aberto(string processo)
        {
            if (processo == "") return false;
            var ps = Process.GetProcessesByName(processo);
            foreach (var p in ps) p.Dispose();
            return ps.Length > 0;
        }

        static string NomeNavegador(string p)
        {
            switch (p) { case "chrome": return "Chrome"; case "msedge": return "Edge"; case "brave": return "Brave"; case "vivaldi": return "Vivaldi"; case "opera": return "Opera"; case "firefox": return "Firefox"; }
            return p;
        }

        // ---------------------------------------------------------------- limpeza
        public long Liberado { get { return Itens.Where(i => i.Feito != null).Sum(i => i.Feito.Bytes); } }

        // Cancelar no meio para com segurança: o que já foi apagado fica contado
        public void Limpar(List<ItemLimpeza> escolhidos)
        {
            total = Math.Max(1, escolhidos.Sum(i => i.Analise.Bytes)); andado = 0; indice = 0; quantos = escolhidos.Count;
            foreach (var i in Itens) { i.Feito = null; i.Falhou = false; }
            Directory.CreateDirectory(App.PastaLogs);
            ArquivoLista = Path.Combine(App.PastaLogs, "limpeza-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
            using (lista = new StreamWriter(ArquivoLista, false, new UTF8Encoding(true)))
            {
                lista.WriteLine(App.Simular ? "SIMULAÇÃO: nada foi apagado. Estes arquivos seriam apagados." : "Arquivos apagados pelo OmniTune em " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
                foreach (var i in escolhidos)
                {
                    if (Parar()) break;
                    lista.WriteLine(); lista.WriteLine("== " + i.Nome);
                    i.Obs = "";
                    Avisar(i.Nome);
                    try
                    {
                        if (i.AoLimpar != null) i.AoLimpar(i, this); else LimparAlvos(i);
                    }
                    catch (Exception ex) { i.Falhou = true; i.Obs = ex.Message; App.Log("Limpeza de " + i.Nome + ": " + ex); }
                    if (i.Feito == null) i.Feito = new Arquivos.Contagem();
                    indice++;
                    App.Log(string.Format("Limpeza · {0}: {1} em {2} arquivo(s), {3} em uso, {4} sem permissão. {5}", i.Nome, Ui.Tamanho(i.Feito.Bytes), i.Feito.Arquivos, i.Feito.EmUso, i.Feito.Negados, i.Obs));
                }
            }
            var feitos = escolhidos.Where(i => i.Feito != null && !i.Falhou && (i.Feito.Arquivos > 0 || i.SemTamanho)).ToList();
            if (!App.Simular && feitos.Count > 0)
                Historico.Registrar("limpeza", "Limpeza: " + Ui.Tamanho(Liberado) + " liberados", string.Join(", ", feitos.Select(i => i.Nome)));
        }

        void Avisar(string nome) { T.Progresso(Math.Min(99, 100.0 * andado / total), (App.Simular ? "Simulando: " : "Limpando: ") + nome); }

        void LimparAlvos(ItemLimpeza i)
        {
            i.Feito = new Arquivos.Contagem();
            var pulados = new List<string>();
            foreach (var a in i.Alvos())
            {
                if (Parar()) break;
                // Mexer no cache com o navegador aberto pode estragá-lo
                if (Aberto(a.Programa)) { if (!pulados.Contains(NomeNavegador(a.Programa))) pulados.Add(NomeNavegador(a.Programa)); continue; }
                i.Feito.Somar(Arquivos.Percorrer(a, App.Simular ? Arquivos.Modo.Simular : Arquivos.Modo.Apagar, Parar,
                    b => { andado += b; Avisar(i.Nome); },
                    (c, b, ok) => lista.WriteLine((ok ? "" : "[não deu para apagar] ") + c + "\t" + Ui.Tamanho(b))));
            }
            if (pulados.Count > 0) i.Obs = string.Join(" e ", pulados) + (pulados.Count == 1 ? " estava aberto e foi pulado" : " estavam abertos e foram pulados") + ".";
        }

        // ---------------------------------------------------------------- itens especiais
        static void LimparUpdate(ItemLimpeza i, Limpeza l)
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
                if (k != null) { i.Obs = "Há uma atualização esperando o PC reiniciar. Reinicie e limpe depois."; return; }
            if (App.Simular) { l.LimparAlvos(i); return; }
            var religar = new List<string>();
            try
            {
                foreach (var nome in new[] { "wuauserv", "bits" })
                    using (var s = new ServiceController(nome))
                    {
                        if (s.Status == ServiceControllerStatus.Stopped) continue;
                        religar.Add(nome);
                        if (s.Status != ServiceControllerStatus.StopPending) s.Stop();
                        try { s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(40)); }
                        catch (System.ServiceProcess.TimeoutException) { throw new Exception("O Windows Update está ocupado. Tente de novo mais tarde."); }
                    }
                l.LimparAlvos(i);
            }
            finally
            {
                religar.Reverse();
                foreach (var nome in religar)
                    try
                    {
                        using (var s = new ServiceController(nome))
                        {
                            if (s.Status == ServiceControllerStatus.StopPending) s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(40));
                            if (s.Status == ServiceControllerStatus.Stopped) s.Start();
                        }
                    }
                    catch (Exception ex) { i.Obs = "O serviço " + nome + " não voltou sozinho. Reinicie o PC."; App.Log("Religar " + nome + ": " + ex.Message); }
            }
        }

        static double PowerShell(string comando)
        {
            string saida = "";
            int cod = Sistema.Executar(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"$ErrorActionPreference='Stop'; try { " + comando + " } catch { 'ERRO ' + $_.Exception.Message; exit 1 }\"", x => saida = x.Trim() == "" ? saida : x.Trim(), 60);
            if (cod != 0) throw new Exception(saida.StartsWith("ERRO ") ? saida.Substring(5) : "O Windows não respondeu.");
            double v; double.TryParse(saida, NumberStyles.Any, CultureInfo.InvariantCulture, out v);
            return v;
        }
        const string TamanhoEntrega = "$t=[long]0; foreach($x in @(Get-DeliveryOptimizationStatus)){ $t+=[long]$x.FileSizeInCache }; $t.ToString()";

        static void AnalisarEntrega(ItemLimpeza i, Limpeza l)
        {
            long b = (long)PowerShell(TamanhoEntrega);
            i.Analise = new Arquivos.Contagem { Bytes = b, Arquivos = b > 0 ? 1 : 0 };
        }
        static void LimparEntrega(ItemLimpeza i, Limpeza l)
        {
            if (!App.Simular) PowerShell("Delete-DeliveryOptimizationCache -Force | Out-Null");
            long resta = App.Simular ? 0 : (long)PowerShell(TamanhoEntrega);
            i.Feito = new Arquivos.Contagem { Bytes = Math.Max(0, i.Analise.Bytes - resta), Arquivos = i.Analise.Arquivos };
        }

        static void LimparMiniaturas(ItemLimpeza i, Limpeza l)
        {
            if (App.Simular) { l.LimparAlvos(i); return; }
            int sessao = Process.GetCurrentProcess().SessionId;
            foreach (var p in Process.GetProcessesByName("explorer"))
                using (p) if (p.SessionId == sessao) { p.Kill(); p.WaitForExit(5000); }
            // O Windows reabre o Explorer sozinho em instantes: tenta várias vezes nesse intervalo
            var soma = new Arquivos.Contagem();
            for (int n = 0; n < 8; n++)
            {
                l.LimparAlvos(i);
                soma.Bytes += i.Feito.Bytes; soma.Arquivos += i.Feito.Arquivos; soma.EmUso = i.Feito.EmUso;
                if (i.Feito.EmUso == 0) break;
                Thread.Sleep(150);
            }
            i.Feito = soma;
            var fim = DateTime.Now.AddSeconds(8);
            while (!Aberto("explorer") && DateTime.Now < fim) Thread.Sleep(200);
            if (!Aberto("explorer")) Process.Start(Path.Combine(Locais.Windows, "explorer.exe"));
        }

        static long EspacoLivre() { return new DriveInfo(Locais.Disco).AvailableFreeSpace; }

        static void LimparComponentes(ItemLimpeza i, Limpeza l)
        {
            if (App.Simular) { i.Obs = "Não roda na simulação."; return; }
            long antes = EspacoLivre();
            int cod = Sistema.Executar(Path.Combine(Environment.SystemDirectory, "dism.exe"), "/Online /English /Cleanup-Image /StartComponentCleanup", x =>
            {
                var m = Regex.Match(x, @"(\d+)[.,]\d+%");
                if (m.Success) l.T.Progresso(double.Parse(m.Groups[1].Value), "Componentes antigos do Windows: " + m.Groups[1].Value + "%");
            }, 0);
            if (cod != 0 && cod != 3010) throw new Exception("O Windows não conseguiu concluir (código " + cod + "). Reinicie o PC e tente de novo.");
            i.Feito = new Arquivos.Contagem { Bytes = Math.Max(0, EspacoLivre() - antes) };
            if (cod == 3010) i.Obs = "Termina quando o PC reiniciar.";
        }

        static void AnalisarWindowsOld(ItemLimpeza i, Limpeza l)
        {
            // Só soma os tamanhos; quem apaga é a Limpeza de Disco do Windows
            long b = 0, n = 0; var pilha = new Stack<string>(); pilha.Push(WindowsOld);
            while (pilha.Count > 0 && !l.Parar())
            {
                var p = pilha.Pop();
                try { foreach (var f in new DirectoryInfo(p).GetFiles()) { b += f.Length; n++; } } catch { }
                foreach (var d in Arquivos.Filhas(p)) pilha.Push(d);
            }
            i.Analise = new Arquivos.Contagem { Bytes = b, Arquivos = Math.Max(1, n) };
            i.Lugares.Add(Tuple.Create(WindowsOld, b));
        }

        // Usa a própria Limpeza de Disco do Windows, marcando só "instalações anteriores": ela cuida das permissões do jeito certo
        static void LimparWindowsOld(ItemLimpeza i, Limpeza l)
        {
            if (App.Simular) { i.Feito = i.Analise; return; }
            const string marca = "StateFlags7341";
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Previous Installations", true))
            {
                if (k == null) throw new Exception("Este Windows não oferece essa limpeza.");
                k.SetValue(marca, 2, Microsoft.Win32.RegistryValueKind.DWord);
                try { Sistema.Executar(Path.Combine(Environment.SystemDirectory, "cleanmgr.exe"), "/sagerun:7341", null, 0); }
                finally { k.DeleteValue(marca, false); }
            }
            if (Directory.Exists(WindowsOld)) i.Obs = "O Windows ainda está terminando, ou deixou parte da pasta.";
            else i.Feito = i.Analise;
        }

        // ---------------------------------------------------------------- limpeza automática da semana (sem janela)
        public static int Agendada()
        {
            App.Log("Limpeza agendada: início");
            var l = new Limpeza { T = Tarefa.SemTela() };
            l.Itens.RemoveAll(i => !i.Agendavel);
            l.Analisar();
            var lista = l.Itens.Where(i => i.Existe).ToList();
            if (lista.Count > 0) l.Limpar(lista);
            App.Log("Limpeza agendada: fim, " + Ui.Tamanho(l.Liberado));
            return 0;
        }
    }
}
