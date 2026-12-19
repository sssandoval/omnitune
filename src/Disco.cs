using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

namespace OmniTune
{
    public class PastaLida
    {
        public string Nome, Caminho;
        public long Tamanho, Arquivos;
        public bool Negada;      // o Windows não deixou abrir
        public bool TemDll;      // é a pasta de um programa
        public PastaLida Pai;
        public List<PastaLida> Filhas = new List<PastaLida>();
    }

    public class ArquivoLido
    {
        public string Nome; public PastaLida Pasta;
        public long Tamanho;     // o que ocupa no disco
        public long Conteudo;    // o tamanho do arquivo; maior que o de cima se ele estiver comprimido ou só na nuvem
        public long Criado, Escrito;
        public string Protegido; // motivo para não poder sair, ou null
        public string Caminho { get { return Path.Combine(Pasta.Caminho, Nome); } }
    }

    public class GrupoIgual
    {
        public List<ArquivoLido> Copias = new List<ArquivoLido>();
        public long Tamanho { get { return Copias[0].Tamanho; } }
        public long Sobra { get { return Copias.Sum(c => c.Tamanho) - Copias.Max(c => c.Tamanho); } }
    }

    // Tudo o que foi lido de uma unidade ou pasta. Só leitura.
    public class Leitura
    {
        public const long Minimo = 1048576;   // arquivos menores que 1 MB só entram na soma das pastas
        public static int Leitores = 4;
        public PastaLida Raiz;
        public List<ArquivoLido> Grandes = new List<ArquivoLido>();   // do maior para o menor
        public long Arquivos; public int Negadas;

        public static Leitura Ler(Tarefa t, string caminho)
        {
            caminho = Path.GetFullPath(caminho); if (caminho.Length > 3) caminho = caminho.TrimEnd('\\');
            var l = new Leitura { Raiz = new PastaLida { Nome = caminho, Caminho = caminho } };
            double usado = 0;
            if (caminho.Length == 3) try { var d = new DriveInfo(caminho); usado = d.TotalSize - d.TotalFreeSpace; } catch (IOException) { }
            // Vários leitores ao mesmo tempo: o disco responde melhor com mais de um pedido na fila
            var todas = new List<PastaLida>(); var pilha = new Stack<PastaLida>(); pilha.Push(l.Raiz);
            int lendo = 0; long lido = 0; Exception erro = null;
            ThreadStart ler = () =>
            {
                var grandes = new List<ArquivoLido>(); var novas = new List<PastaLida>();
                while (true)
                {
                    PastaLida p;
                    lock (pilha)
                    {
                        while (pilha.Count == 0 && lendo > 0 && !t.Cancelada && erro == null) Monitor.Wait(pilha, 200);
                        if (pilha.Count == 0 || t.Cancelada || erro != null) { l.Grandes.AddRange(grandes); Monitor.PulseAll(pilha); return; }
                        p = pilha.Pop(); todas.Add(p); lendo++;
                    }
                    bool ok = true; novas.Clear();
                    try
                    {
                        ok = OmniTune.Arquivos.Listar(p.Caminho, e =>
                        {
                            if (t.Cancelada) return false;
                            if (e.Link) return true;   // junções e links apontam para outro lugar: contaria duas vezes
                            if (e.EhPasta) { var f = new PastaLida { Nome = e.Nome, Caminho = Path.Combine(p.Caminho, e.Nome), Pai = p }; p.Filhas.Add(f); novas.Add(f); return true; }
                            p.Tamanho += e.Tamanho; p.Arquivos++;
                            if (e.Nome.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) p.TemDll = true;
                            if (e.Tamanho >= Minimo) grandes.Add(De(p, e));
                            return true;
                        });
                    }
                    catch (Exception ex) { lock (pilha) erro = ex; }
                    long arqs, soma;
                    lock (pilha)
                    {
                        if (!ok) { p.Negada = true; l.Negadas++; }
                        arqs = l.Arquivos += p.Arquivos; soma = lido += p.Tamanho; lendo--;
                        foreach (var f in novas) pilha.Push(f);
                        Monitor.PulseAll(pilha);
                    }
                    t.Progresso(usado > 0 ? Math.Min(99, 100 * soma / usado) : -1, arqs.ToString("N0") + " arquivos, " + Ui.Tamanho(soma));
                }
            };
            var fios = Enumerable.Range(0, Leitores).Select(n => new Thread(ler) { IsBackground = true }).ToList();
            foreach (var x in fios) x.Start();
            foreach (var x in fios) x.Join();
            if (erro != null) throw new Exception("A leitura parou: " + erro.Message, erro);
            t.Conferir();
            if (l.Raiz.Negada) throw new Exception("O Windows não deixou abrir " + caminho + ".");
            // As filhas entram na lista sempre depois da mãe: de trás para frente, cada soma já está completa
            for (int i = todas.Count - 1; i > 0; i--) { todas[i].Pai.Tamanho += todas[i].Tamanho; todas[i].Pai.Arquivos += todas[i].Arquivos; }
            l.Grandes.Sort((a, b) => b.Tamanho.CompareTo(a.Tamanho));
            foreach (var a in l.Grandes) a.Protegido = Protecao.Motivo(a.Caminho, false);
            return l;
        }

        static ArquivoLido De(PastaLida p, Arquivos.Entrada e) { return new ArquivoLido { Nome = e.Nome, Pasta = p, Tamanho = e.Tamanho, Conteudo = e.Conteudo, Criado = e.Criado, Escrito = e.Escrito }; }

        // Os arquivos soltos de uma pasta, lidos na hora para não guardar milhões deles na memória
        public static List<ArquivoLido> Soltos(PastaLida p)
        {
            var l = new List<ArquivoLido>();
            OmniTune.Arquivos.Listar(p.Caminho, e => { if (!e.EhPasta && !e.Link) l.Add(De(p, e)); return true; });
            foreach (var a in l) a.Protegido = Protecao.Motivo(a.Caminho, false);
            return l;
        }

        // Depois de ir para a Lixeira: acerta as somas sem ler tudo de novo
        public void Esquecer(PastaLida p)
        {
            for (var x = p.Pai; x != null; x = x.Pai) { x.Tamanho -= p.Tamanho; x.Arquivos -= p.Arquivos; }
            p.Pai.Filhas.Remove(p);
            Grandes.RemoveAll(a => Protecao.Dentro(a.Caminho, p.Caminho));
        }
        public void Esquecer(ArquivoLido a)
        {
            for (var x = a.Pasta; x != null; x = x.Pai) { x.Tamanho -= a.Tamanho; x.Arquivos--; }
            var c = a.Caminho; Grandes.RemoveAll(g => string.Equals(g.Caminho, c, StringComparison.OrdinalIgnoreCase));
        }

        // ---------------------------------------------------------------- duplicados
        static readonly HashSet<string> foraDosIguais = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Jogos", "Games", "node_modules", "venv" };

        // Programas, jogos e projetos repetem arquivos de propósito: tirar uma cópia quebraria um deles
        static bool PodeSerSobra(ArquivoLido a, Dictionary<PastaLida, bool> vistas)
        {
            return a.Protegido == null && a.Tamanho > 0 && PastaComum(a.Pasta, vistas);
        }
        static bool PastaComum(PastaLida p, Dictionary<PastaLida, bool> vistas)
        {
            bool r; if (vistas.TryGetValue(p, out r)) return r;
            r = p.Pai == null ? true : !p.TemDll && !p.Nome.StartsWith(".") && !foraDosIguais.Contains(p.Nome) && PastaComum(p.Pai, vistas);
            if (p.Pai == null) r = !p.Caminho.Split('\\').Any(x => x.StartsWith(".") || foraDosIguais.Contains(x)) && (p.Caminho.Length == 3 || !p.TemDll);
            return vistas[p] = r;
        }

        // Mesmo tamanho, depois mesmo começo e fim, e só então o conteúdo inteiro. Cancelar devolve o que já foi confirmado.
        public List<GrupoIgual> Iguais(Tarefa t)
        {
            var r = new List<GrupoIgual>(); var vistas = new Dictionary<PastaLida, bool>();
            var tam = Grandes.Where(a => PodeSerSobra(a, vistas)).GroupBy(a => a.Conteudo).Where(g => g.Count() > 1).OrderByDescending(g => g.Key).ToList();
            var parecidos = new List<List<ArquivoLido>>(); int n = 0;
            foreach (var g in tam)
            {
                if (t.Cancelada) return r;
                t.Progresso(-1, "Comparando tamanhos, " + (++n) + " de " + tam.Count);
                var ids = new HashSet<string>(); var l = new List<Tuple<string, ArquivoLido>>();
                foreach (var a in g)
                {
                    var f = OmniTune.Arquivos.LerFicha(a.Caminho);
                    if (f == null || f.Conteudo != a.Conteudo || !ids.Add(f.Id)) continue;   // mudou, ou é o mesmo arquivo com dois nomes
                    var h = Resumo(a, true, t, null); if (h != null) l.Add(Tuple.Create(h, a));
                }
                parecidos.AddRange(l.GroupBy(x => x.Item1).Where(x => x.Count() > 1).Select(x => x.Select(y => y.Item2).ToList()));
            }
            double total = Math.Max(1, parecidos.Sum(g => g.Sum(a => (double)a.Conteudo))), feito = 0;
            foreach (var g in parecidos)
            {
                var l = new List<Tuple<string, ArquivoLido>>();
                foreach (var a in g)
                {
                    var h = Resumo(a, false, t, b => { feito += b; t.Progresso(Math.Min(99, 100 * feito / total), "Conferindo o conteúdo, " + Ui.Tamanho(feito) + " de " + Ui.Tamanho(total)); });
                    if (t.Cancelada) return Ordenar(r);
                    if (h != null) l.Add(Tuple.Create(h, a));
                }
                foreach (var x in l.GroupBy(x => x.Item1).Where(x => x.Count() > 1)) r.Add(new GrupoIgual { Copias = x.Select(y => y.Item2).OrderBy(a => a.Criado).ToList() });
            }
            return Ordenar(r);
        }
        static List<GrupoIgual> Ordenar(List<GrupoIgual> l) { return l.OrderByDescending(g => g.Sobra).ToList(); }

        const int Ponta = 65536;
        static string Resumo(ArquivoLido a, bool pontas, Tarefa t, Action<long> passo)
        {
            try
            {
                using (var s = OmniTune.Arquivos.Abrir(a.Caminho)) using (var h = new SHA256Cng())
                {
                    if (s.Length != a.Conteudo) return null;
                    var b = new byte[pontas ? Ponta : 1048576]; int n;
                    if (pontas)
                    {
                        n = Encher(s, b); h.TransformBlock(b, 0, n, null, 0);
                        s.Seek(-Ponta, SeekOrigin.End); n = Encher(s, b); h.TransformBlock(b, 0, n, null, 0);
                    }
                    else while ((n = s.Read(b, 0, b.Length)) > 0) { if (t.Cancelada) return null; h.TransformBlock(b, 0, n, null, 0); passo(n); }
                    h.TransformFinalBlock(b, 0, 0);
                    return Convert.ToBase64String(h.Hash);
                }
            }
            catch (IOException) { return null; }   // em uso ou com erro de leitura: na dúvida, não é duplicado
            catch (UnauthorizedAccessException) { return null; }
        }
        static int Encher(Stream s, byte[] b) { int n = 0, k; while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k; return n; }

        // Última conferência antes de tirar uma cópia: nada mudou desde a comparação e outra cópia vai ficar
        public static string PorQueNao(GrupoIgual g, ArquivoLido sai, HashSet<ArquivoLido> marcados)
        {
            if (!Intacto(sai)) return "mudou depois da comparação";
            return g.Copias.Any(c => c != sai && !marcados.Contains(c) && Intacto(c)) ? null : "nenhuma outra cópia ficaria";
        }
        static bool Intacto(ArquivoLido a) { var f = OmniTune.Arquivos.LerFicha(a.Caminho); return f != null && f.Conteudo == a.Conteudo && f.Escrito == a.Escrito; }
    }

    // O que o OmniTune nunca manda para a Lixeira, com o motivo para mostrar na tela
    public static class Protecao
    {
        static HashSet<string> Nomes(params string[] n) { return new HashSet<string>(n, StringComparer.OrdinalIgnoreCase); }
        static readonly HashSet<string> sistema = Nomes("Windows", "Windows.old", "$Recycle.Bin", "$WinREAgent", "$Windows.~BT", "$Windows.~WS", "System Volume Information", "Recovery", "Boot", "EFI", "PerfLogs", "Documents and Settings", "MSOCache", "bootmgr", "BOOTNXT"),
            programas = Nomes("Program Files", "Program Files (x86)", "ProgramData"),
            jogos = Nomes("steamapps", "Epic Games", "Riot Games", "XboxGames", "WindowsApps", "GOG Galaxy", "GOG Games", "EA Games", "Ubisoft Game Launcher", "Battle.net"),
            saves = Nomes("Saved Games", "My Games", "save", "saves", "SaveData", "SaveGame", "SaveGames", "savestates", "PPSSPP", "memstick"),
            pessoais = Nomes("Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos", "Favorites", "Links", "Contacts", "Searches", "3D Objects");

        public static bool Dentro(string caminho, string pasta) { return caminho.StartsWith(pasta.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        static bool Igual(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        // As pastas pessoais podem ter sido mudadas de lugar (Documentos em D:, por exemplo)
        static readonly string[] fixas = new[] { Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.UserProfile }
            .Select(Environment.GetFolderPath).Where(p => p != "").ToArray();

        static readonly string programa = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;

        // null = pode ir para a Lixeira
        public static string Motivo(string caminho, bool ehPasta)
        {
            if (caminho.Length <= 3 || caminho[1] != ':') return caminho.Length <= 3 ? "É a unidade inteira." : "Lugares da rede não têm Lixeira.";
            var p = caminho.Substring(3).Split('\\');
            if (Dentro(caminho, Locais.Windows) || Igual(caminho, Locais.Windows) || sistema.Contains(p[0])) return "Faz parte do Windows.";
            if (p.Length == 1 && !ehPasta && (p[0].EndsWith(".sys", StringComparison.OrdinalIgnoreCase) || p[0].StartsWith("DumpStack", StringComparison.OrdinalIgnoreCase))) return "Faz parte do Windows.";
            if (programas.Contains(p[0])) return "É de um programa instalado. Desinstale o programa pelo Windows.";
            if (p.Any(x => jogos.Contains(x))) return "É de um jogo. Desinstale pela loja dele.";
            if (p.Any(x => saves.Contains(x))) return "Pode ter jogos salvos.";
            if (Igual(caminho, Locais.Usuarios) || (ehPasta && Dentro(Locais.Usuarios, caminho))) return "Guarda as contas do Windows.";
            if (Dentro(caminho, Locais.Usuarios))
            {
                var u = caminho.Substring(Locais.Usuarios.TrimEnd('\\').Length + 1).Split('\\');
                if (u.Length == 1) return "É a pasta de uma conta do Windows.";
                if (string.Equals(u[1], "AppData", StringComparison.OrdinalIgnoreCase) || (u[1].StartsWith(".") && (ehPasta || u.Length > 2))) return "São dados de programas. Use a Limpeza para o que é temporário.";
                if (u.Length == 2 && (ehPasta ? pessoais.Contains(u[1]) || u[1].StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) : u[1].StartsWith("NTUSER", StringComparison.OrdinalIgnoreCase)))
                    return ehPasta ? "É uma pasta pessoal do Windows. Entre nela e escolha o que sai." : "Faz parte do Windows.";
            }
            if (ehPasta && fixas.Any(f => Igual(f, caminho) || Dentro(f, caminho))) return "É uma pasta pessoal do Windows. Entre nela e escolha o que sai.";
            if (Igual(App.PastaDados, caminho) || Dentro(caminho, App.PastaDados) || Dentro(App.PastaDados, caminho)) return "É do próprio OmniTune.";
            // Só o .exe e as pastas acima dele: o vizinho de um OmniTune.exe em Downloads continua podendo sair
            if (Igual(programa, caminho) || Dentro(programa, caminho)) return "É do próprio OmniTune.";
            return null;
        }

        // Para pastas, olha também o que existe lá dentro
        public static string Motivo(PastaLida p)
        {
            var m = Motivo(p.Caminho, true); if (m != null) return m;
            if (p.Negada) return "O Windows não deixou ver o que tem dentro.";
            var pilha = new Stack<PastaLida>(p.Filhas);
            while (pilha.Count > 0)
            {
                var x = pilha.Pop();
                if (x.Negada) return "O Windows não deixou ver tudo o que tem dentro.";
                if (jogos.Contains(x.Nome) || saves.Contains(x.Nome)) return "Tem jogos ou jogos salvos dentro.";
                foreach (var f in x.Filhas) pilha.Push(f);
            }
            return null;
        }
    }

    // Manda para a Lixeira, e só para a Lixeira: se o Windows fosse apagar de vez, a operação é recusada
    public static class Lixeira
    {
        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItem { void BindToHandler(IntPtr c, ref Guid b, ref Guid r, out IntPtr v); void GetParent(out IShellItem p); void GetDisplayName(uint tipo, [MarshalAs(UnmanagedType.LPWStr)] out string nome); }

        [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IFileOperationProgressSink s, out uint c); void Unadvise(uint c);
            void SetOperationFlags(uint f); void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string m); void SetProgressDialog(IntPtr d); void SetProperties(IntPtr p); void SetOwnerWindow(IntPtr h);
            void ApplyPropertiesToItem(IntPtr i); void ApplyPropertiesToItems(IntPtr i);
            void RenameItem(IntPtr i, IntPtr n, IntPtr s); void RenameItems(IntPtr i, IntPtr n);
            void MoveItem(IntPtr i, IntPtr d, IntPtr n, IntPtr s); void MoveItems(IntPtr i, IntPtr d);
            void CopyItem(IntPtr i, IntPtr d, IntPtr n, IntPtr s); void CopyItems(IntPtr i, IntPtr d);
            void DeleteItem(IShellItem i, IFileOperationProgressSink s); void DeleteItems(IntPtr i);
            void NewItem(IntPtr d, uint a, IntPtr n, IntPtr t, IntPtr s);
            [PreserveSig] int PerformOperations(); void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool a);
        }

        [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IFileOperationProgressSink
        {
            [PreserveSig] int StartOperations(); [PreserveSig] int FinishOperations(int r);
            [PreserveSig] int PreRenameItem(uint f, IntPtr i, IntPtr n); [PreserveSig] int PostRenameItem(uint f, IntPtr i, IntPtr n, int r, IntPtr x);
            [PreserveSig] int PreMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n); [PreserveSig] int PostMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr x);
            [PreserveSig] int PreCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n); [PreserveSig] int PostCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr x);
            [PreserveSig] int PreDeleteItem(uint f, IntPtr i); [PreserveSig] int PostDeleteItem(uint f, IntPtr i, int r, IShellItem x);
            [PreserveSig] int PreNewItem(uint f, IntPtr d, IntPtr n); [PreserveSig] int PostNewItem(uint f, IntPtr d, IntPtr n, IntPtr t, uint a, int r, IntPtr x);
            [PreserveSig] int UpdateProgress(uint t, uint s); [PreserveSig] int ResetTimer(); [PreserveSig] int PauseTimer(); [PreserveSig] int ResumeTimer();
        }

        [ComVisible(true)]
        public class Vigia : IFileOperationProgressSink
        {
            const int Aborta = unchecked((int)0x80004004);
            public bool Recusou; public string Novo; public int Erro;
            // 0x80 = o Windows confirma que vai para a Lixeira. Sem isso seria apagado de vez.
            public int PreDeleteItem(uint f, IntPtr i) { if ((f & 0x80) != 0) return 0; Recusou = true; return Aborta; }
            public int PostDeleteItem(uint f, IntPtr i, int r, IShellItem x) { if (r < 0) Erro = r; if (x != null) try { x.GetDisplayName(0x80058000, out Novo); } catch (COMException) { Novo = "?"; } return 0; }
            public int StartOperations() { return 0; } public int FinishOperations(int r) { return 0; }
            public int PreRenameItem(uint f, IntPtr i, IntPtr n) { return 0; } public int PostRenameItem(uint f, IntPtr i, IntPtr n, int r, IntPtr x) { return 0; }
            public int PreMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n) { return 0; } public int PostMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr x) { return 0; }
            public int PreCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n) { return 0; } public int PostCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr x) { return 0; }
            public int PreNewItem(uint f, IntPtr d, IntPtr n) { return 0; } public int PostNewItem(uint f, IntPtr d, IntPtr n, IntPtr t, uint a, int r, IntPtr x) { return 0; }
            public int UpdateProgress(uint t, uint s) { return 0; } public int ResetTimer() { return 0; } public int PauseTimer() { return 0; } public int ResumeTimer() { return 0; }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateItemFromParsingName(string n, IntPtr c, ref Guid r, out IShellItem i);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeNameForVolumeMountPoint(string p, System.Text.StringBuilder n, int t);

        // O que não cabe na Lixeira o Windows apaga de vez, sem avisar nem pela Vigia (testado no Windows 10), e quando ela
        // enche apaga os mais antigos. Esta conta, com folga, é a trava que vale.
        public static string SemEspaco(string caminho, long tamanho)
        {
            var d = new DriveInfo(caminho.Substring(0, 3));
            if (d.DriveType != DriveType.Fixed) return "esta unidade não tem Lixeira";
            const string bb = @"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket";
            double max = d.TotalSize * 0.05; bool direto = false;
            var sb = new System.Text.StringBuilder(100);
            if (GetVolumeNameForVolumeMountPoint(d.Name, sb, sb.Capacity))
            {
                var id = sb.ToString(); id = id.Substring(id.IndexOf('{')).TrimEnd('\\');
                using (var k = Registry.CurrentUser.OpenSubKey(bb + @"\Volume\" + id))
                    if (k != null) { max = Convert.ToDouble(k.GetValue("MaxCapacity", 0)) * 1048576; direto = Convert.ToInt32(k.GetValue("NukeOnDelete", 0)) == 1; }
            }
            foreach (var h in new[] { Registry.CurrentUser, Registry.LocalMachine })
                using (var k = h.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer")) if (k != null && Convert.ToInt32(k.GetValue("NoRecycleFiles", 0)) == 1) direto = true;
            if (direto) return "a Lixeira desta unidade está desligada";
            double ja;
            try { ja = Arquivos.Lixeira(d.Name).Bytes; } catch (System.ComponentModel.Win32Exception) { return "esta unidade não tem Lixeira"; }
            max *= 0.9;
            return ja + tamanho <= max ? null : "não cabe na Lixeira de " + d.Name.TrimEnd('\\') + " (" + Ui.Tamanho(Math.Max(0, max - ja)) + " livres nela) e o Windows apagaria de vez";
        }

        // O tamanho de agora, inteiro: a Lixeira não desconta compressão nem espaços vazios. -1 = não deu para ver tudo.
        static long Medir(string caminho, bool ehPasta)
        {
            if (!ehPasta) { var f = Arquivos.LerFicha(caminho); return f == null ? -1 : f.Conteudo; }
            long soma = 0; var pilha = new Stack<string>(); pilha.Push(caminho);
            while (pilha.Count > 0)
            {
                var p = pilha.Pop();
                if (!Arquivos.Listar(p, e => { if (!e.Link) { if (e.EhPasta) pilha.Push(Path.Combine(p, e.Nome)); else soma += e.Conteudo; } return true; })) return -1;
            }
            return soma;
        }

        // Devolve null se foi para a Lixeira, ou o motivo. onde recebe o lugar novo do arquivo.
        public static string Enviar(string caminho, bool ehPasta, out string onde)
        {
            onde = null;
            var m = Protecao.Motivo(caminho, ehPasta); if (m != null) return m;
            if (Arquivos.PassaPorLink(caminho)) return "é um link para outro lugar";
            long tamanho = Medir(caminho, ehPasta); if (tamanho < 0) return "não foi encontrado ou o Windows não deixou abrir";
            m = SemEspaco(caminho, tamanho); if (m != null) return m;
            if (App.Simular) return null;
            return EnviarJa(caminho, out onde);
        }

        public static string EnviarJa(string caminho, out string onde)
        {
            onde = null;
            IFileOperation op = null; IShellItem item = null; var v = new Vigia();
            try
            {
                var iid = typeof(IShellItem).GUID; SHCreateItemFromParsingName(caminho, IntPtr.Zero, ref iid, out item);
                op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09")));
                op.SetOperationFlags(0x40 | 0x10 | 0x4 | 0x400 | 0x80000);   // Lixeira, sem perguntas nem janelas do Windows
                op.DeleteItem(item, v);
                int r = op.PerformOperations();
                if (v.Recusou) return "o Windows apagaria de vez em vez de mandar para a Lixeira";
                if (v.Novo != null) { onde = v.Novo; return null; }
                if (v.Erro != 0) r = v.Erro;
                if (r >= 0 && Arquivos.LerFicha(caminho) == null) return "o Windows apagou de vez, sem passar pela Lixeira";
                return Mensagem(r);
            }
            catch (COMException ex) { return Mensagem(ex.ErrorCode); }
            catch (IOException) { return "não foi encontrado"; }
            finally { if (op != null) Marshal.ReleaseComObject(op); if (item != null) Marshal.ReleaseComObject(item); }
        }
        static string Mensagem(int r)
        {
            uint u = (uint)r; uint c = u & 0xFFFF;
            if (c == 32 || u == 0x80270024 || u == 0x80270027) return "está aberto em outro programa";
            if (c == 5 || u == 0x80270021 || u == 0x80270022) return "o Windows não deu permissão";
            if (c == 2 || c == 3) return "não foi encontrado";
            return "o Windows recusou (código " + u.ToString("X8") + ")";
        }
    }
}
