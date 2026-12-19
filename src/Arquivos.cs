using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace OmniTune
{
    // Um lugar a limpar. A pasta em si nunca é apagada, só o que está dentro.
    public class Alvo
    {
        public string Pasta;
        public string Final = "";          // só arquivos com este final (".log", "MEMORY.DMP"); vazio = todos
        public string Comeco = "";         // só arquivos com este começo ("thumbcache_")
        public bool Subpastas = true;
        public TimeSpan Idade = TimeSpan.Zero;   // mexidos há menos tempo que isso ficam
        public string Programa = "";       // se este processo estiver aberto, o lugar inteiro é pulado

        public Alvo(string pasta) { Pasta = pasta; }

        public bool Serve(string nome)
        {
            return nome.EndsWith(Final, StringComparison.OrdinalIgnoreCase) && nome.StartsWith(Comeco, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Pastas do sistema. Ficam em variáveis para os testes apontarem para pastas falsas.
    public static class Locais
    {
        public static string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        public static string ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        public static string Usuario = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static string Usuarios = Path.GetDirectoryName(Usuario);
        public static string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string Temp = Arquivos.NomeLongo(Path.GetTempPath().TrimEnd('\\'));
        public static string Disco { get { return Path.GetPathRoot(Windows); } }
    }

    // Percorre e apaga arquivos direto pela API do Windows: aguenta caminhos longos e nunca entra em junções ou links
    public static class Arquivos
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ACHADO
        {
            public uint Atributos;
            public System.Runtime.InteropServices.ComTypes.FILETIME Criado, Acesso, Escrito;
            public uint TamanhoAlto, TamanhoBaixo, R0, R1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Nome;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Curto;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileEx(string n, int nivel, out ACHADO a, int op, IntPtr f, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool FindNextFile(IntPtr h, out ACHADO a);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFile(string n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool RemoveDirectory(string n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFileAttributes(string n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetFileAttributes(string n, uint a);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string n, uint acesso, uint divide, IntPtr s, uint modo, uint flags, IntPtr m);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetLongPathName(string curto, StringBuilder longo, int tam);

        const uint PASTA = 0x10, LINK = 0x400, SO_LEITURA = 1, NADA = 0xFFFFFFFF;
        static readonly IntPtr Invalido = new IntPtr(-1);

        static string P(string c) { return c.StartsWith(@"\\") ? c : @"\\?\" + c; }

        // "C:\Users\LUCASS~1\..." vira o nome completo, senão a mesma pasta seria contada duas vezes
        public static string NomeLongo(string caminho)
        {
            var sb = new StringBuilder(1024);
            int n = GetLongPathName(caminho, sb, sb.Capacity);
            return n > 0 && n < sb.Capacity ? sb.ToString() : caminho;
        }

        public static bool Existe(string pasta) { uint a = GetFileAttributes(P(pasta)); return a != NADA && (a & PASTA) != 0; }

        // A pasta, ou alguma acima dela, é junção/link? Nesse caso o conteúdo está em outro lugar e não deve ser tocado.
        public static bool PassaPorLink(string pasta)
        {
            for (var p = pasta; p != null && Path.GetPathRoot(p) != p; p = Path.GetDirectoryName(p))
            {
                uint a = GetFileAttributes(P(p));
                if (a != NADA && (a & LINK) != 0) return true;
            }
            return false;
        }

        static bool Dentro(string caminho, string raiz) { return caminho.StartsWith(raiz.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        static bool Igual(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        // Última trava antes de apagar: mesmo que uma lista de caminhos venha errada, só passa o que está previsto aqui
        public static bool Permitido(Alvo a)
        {
            string p;
            try { p = Path.GetFullPath(a.Pasta).TrimEnd('\\'); } catch { return false; }
            if (!Igual(p, a.Pasta)) return false;   // caminho com ".." ou incompleto
            string w = Locais.Windows;
            foreach (var s in new[] { "Temp", @"SoftwareDistribution\Download", "Minidump", @"Logs\CBS", "Panther", "Prefetch" })
                if (Igual(p, Path.Combine(w, s))) return true;
            if (Igual(p, w)) return !a.Subpastas && a.Final == "MEMORY.DMP";
            if (Igual(p, Path.Combine(w, @"System32\spool\PRINTERS"))) return !a.Subpastas && (a.Final == ".spl" || a.Final == ".shd");
            string wer = Path.Combine(Locais.ProgramData, @"Microsoft\Windows\WER");
            if (Igual(p, Path.Combine(wer, "ReportArchive")) || Igual(p, Path.Combine(wer, "ReportQueue"))) return true;
            // Nos perfis: só dentro de AppData, e só pastas cujo nome é de cache, temporário ou relatório de erro
            if (Dentro(p, Locais.Usuarios))
            {
                var resto = p.Substring(Locais.Usuarios.TrimEnd('\\').Length + 1).Split('\\');
                if (resto.Length >= 4 && Igual(resto[1], "AppData"))
                {
                    var nome = resto[resto.Length - 1];
                    if (Igual(nome, "Explorer")) return !a.Subpastas && a.Final == ".db" && a.Comeco.EndsWith("cache_");
                    if (nomesPermitidos.Contains(nome, StringComparer.OrdinalIgnoreCase)) return true;
                }
            }
            // %TEMP% que a pessoa mudou de lugar
            var fim = Path.GetFileName(p);
            return Igual(p, Locais.Temp) && (Igual(fim, "Temp") || Igual(fim, "Tmp"));
        }

        static readonly string[] nomesPermitidos = { "Temp", "CrashDumps", "D3DSCache", "DxCache", "DXCache", "DxcCache", "GLCache", "VkCache",
            "Cache", "Code Cache", "GPUCache", "CacheStorage", "ScriptCache", "ShaderCache", "GrShaderCache", "cache2", "startupCache" };

        public class Contagem
        {
            public long Bytes, Arquivos, EmUso, BytesEmUso, Negados, BytesNegados, Recentes; public int SemAcesso;
            public void Somar(Contagem c) { Bytes += c.Bytes; Arquivos += c.Arquivos; EmUso += c.EmUso; BytesEmUso += c.BytesEmUso; Negados += c.Negados; BytesNegados += c.BytesNegados; Recentes += c.Recentes; SemAcesso += c.SemAcesso; }
        }

        static DateTime Data(System.Runtime.InteropServices.ComTypes.FILETIME f)
        {
            try { return DateTime.FromFileTimeUtc(((long)f.dwHighDateTime << 32) | (uint)f.dwLowDateTime); } catch { return DateTime.UtcNow; }
        }

        public enum Modo { Contar, Simular, Apagar }

        // Contar: soma os tamanhos. Simular: também confere se daria para apagar. Apagar: apaga.
        // parar e passo são consultados a cada arquivo. registrar recebe (caminho, tamanho, apagou).
        public static Contagem Percorrer(Alvo alvo, Modo modo, Func<bool> parar, Action<long> passo, Action<string, long, bool> registrar)
        {
            var c = new Contagem();
            if (!Permitido(alvo)) { App.Log("BLOQUEADO, fora da lista de lugares permitidos: " + alvo.Pasta); throw new InvalidOperationException("Lugar fora da lista permitida: " + alvo.Pasta); }
            if (!Existe(alvo.Pasta)) return c;
            if (PassaPorLink(alvo.Pasta)) { App.Log("Pulado, é um link para outro lugar: " + alvo.Pasta); return c; }
            var limite = DateTime.UtcNow - alvo.Idade;
            var pilha = new Stack<string>(); var pastas = new List<string>();
            pilha.Push(alvo.Pasta);
            while (pilha.Count > 0 && !parar())
            {
                var pasta = pilha.Pop();
                // As pastas de trabalho do próprio OmniTune ficam de fora, mesmo que estejam num temporário
                if (Igual(pasta, App.PastaDados) || Igual(pasta, AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'))) continue;
                ACHADO a;
                var h = FindFirstFileEx(P(pasta) + @"\*", 1, out a, 0, IntPtr.Zero, 2);
                if (h == Invalido) { if (Marshal.GetLastWin32Error() != 2) c.SemAcesso++; continue; }
                try
                {
                    do
                    {
                        if (a.Nome == "." || a.Nome == ".." || (a.Atributos & LINK) != 0) continue;   // links ficam como estão
                        var caminho = pasta + "\\" + a.Nome;
                        var data = Data(a.Criado); var esc = Data(a.Escrito); if (esc > data) data = esc;
                        bool recente = alvo.Idade > TimeSpan.Zero && data > limite;
                        if ((a.Atributos & PASTA) != 0)
                        {
                            if (!alvo.Subpastas) continue;
                            pilha.Push(caminho);
                            if (!recente) pastas.Add(caminho);
                            continue;
                        }
                        if (!alvo.Serve(a.Nome)) continue;
                        if (recente) { c.Recentes++; continue; }
                        long tam = ((long)a.TamanhoAlto << 32) | a.TamanhoBaixo;
                        int erro = 0;
                        bool ok = modo == Modo.Contar || (modo == Modo.Simular ? DaParaApagar(caminho, out erro) : Apagar(caminho, a.Atributos, out erro));
                        if (ok) { c.Arquivos++; c.Bytes += tam; }
                        else if (erro == 5) { c.Negados++; c.BytesNegados += tam; }   // 5 = acesso negado
                        else { c.EmUso++; c.BytesEmUso += tam; }
                        if (registrar != null) registrar(caminho, tam, ok);
                        if (passo != null) passo(tam);
                    } while (!parar() && FindNextFile(h, out a));
                }
                finally { FindClose(h); }
            }
            // De dentro para fora; RemoveDirectory só funciona em pasta vazia, então nada que ficou se perde.
            // Com filtro de nome, as pastas ficam: o que sobrou nelas não é assunto desta limpeza.
            if (modo == Modo.Apagar && alvo.Final == "" && alvo.Comeco == "")
                for (int i = pastas.Count - 1; i >= 0; i--) RemoveDirectory(P(pastas[i]));
            return c;
        }

        static bool Apagar(string caminho, uint atributos, out int erro)
        {
            bool trava = (atributos & SO_LEITURA) != 0;
            if (trava) SetFileAttributes(P(caminho), atributos & ~SO_LEITURA);
            erro = 0;
            if (DeleteFile(P(caminho))) return true;
            erro = Marshal.GetLastWin32Error();
            if (trava) SetFileAttributes(P(caminho), atributos);
            return false;
        }

        // Abre pedindo permissão para apagar e fecha sem apagar: diz se o arquivo está em uso
        static bool DaParaApagar(string caminho, out int erro)
        {
            var h = CreateFile(P(caminho), 0x00010000, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
            erro = h == Invalido ? Marshal.GetLastWin32Error() : 0;
            if (h == Invalido) return false;
            CloseHandle(h);
            return true;
        }

        // ---- só leitura, para o analisador de disco
        public struct Entrada { public string Nome; public long Tamanho, Conteudo, Criado, Escrito; public bool EhPasta, Link; }
        public class Ficha { public long Conteudo, Escrito; public string Id; }

        [StructLayout(LayoutKind.Sequential)]
        struct FICHA { public uint Atributos, C0, C1, A0, A1, E0, E1, Volume, TamAlto, TamBaixo, Nomes, IdAlto, IdBaixo; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(IntPtr h, out FICHA f);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetCompressedFileSize(string n, out uint alto);

        static long Junta(int alto, int baixo) { return ((long)alto << 32) | (uint)baixo; }

        // Passa por tudo o que está direto na pasta. false = o Windows não deixou abrir. cada devolve false para parar.
        public static bool Listar(string pasta, Func<Entrada, bool> cada)
        {
            ACHADO a;
            var h = FindFirstFileEx(P(pasta.TrimEnd('\\')) + @"\*", 1, out a, 0, IntPtr.Zero, 2);
            if (h == Invalido) return Marshal.GetLastWin32Error() == 2;
            try
            {
                do
                {
                    if (a.Nome == "." || a.Nome == "..") continue;
                    var e = new Entrada { Nome = a.Nome, EhPasta = (a.Atributos & PASTA) != 0, Link = (a.Atributos & LINK) != 0, Criado = Junta(a.Criado.dwHighDateTime, a.Criado.dwLowDateTime), Escrito = Junta(a.Escrito.dwHighDateTime, a.Escrito.dwLowDateTime) };
                    e.Conteudo = e.Tamanho = ((long)a.TamanhoAlto << 32) | a.TamanhoBaixo;
                    if ((a.Atributos & 0x441000) != 0) e.Tamanho = 0;   // só na nuvem (OneDrive): não ocupa o disco
                    else if (!e.EhPasta && (a.Atributos & 0xA00) != 0)   // comprimido ou com espaços vazios: pergunta quanto ocupa
                    {
                        uint alto, baixo = GetCompressedFileSize(P(pasta.TrimEnd('\\') + "\\" + a.Nome), out alto);
                        if (baixo != NADA || Marshal.GetLastWin32Error() == 0) e.Tamanho = ((long)alto << 32) | baixo;
                    }
                    if (!cada(e)) break;
                } while (FindNextFile(h, out a));
            }
            finally { FindClose(h); }
            return true;
        }

        // Tamanho, data e identidade de um arquivo; null se não der para ver
        public static Ficha LerFicha(string caminho)
        {
            var h = CreateFile(P(caminho), 0x80, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
            if (h == Invalido) return null;
            try { FICHA f; return !GetFileInformationByHandle(h, out f) ? null : new Ficha { Conteudo = ((long)f.TamAlto << 32) | f.TamBaixo, Escrito = ((long)f.E1 << 32) | f.E0, Id = f.Volume + "/" + f.IdAlto + "/" + f.IdBaixo }; }
            finally { CloseHandle(h); }
        }

        public static FileStream Abrir(string caminho)
        {
            var h = CreateFile(P(caminho), 0x80000000, 7, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero);   // só leitura, sem atrapalhar quem está usando
            if (h == Invalido) throw new IOException("Não foi possível abrir " + caminho);
            return new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(h, true), FileAccess.Read, 4096);
        }

        // Subpastas diretas de verdade (sem junções)
        public static List<string> Filhas(string pasta)
        {
            try { return new DirectoryInfo(pasta).GetDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0).Select(d => d.FullName).ToList(); }
            catch { return new List<string>(); }
        }

        // ---- Lixeira
        [StructLayout(LayoutKind.Sequential)]
        struct SHQUERYRBINFO { public int cbSize; public long Tamanho, Itens; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string raiz, ref SHQUERYRBINFO i);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string raiz, int flags);

        public static Contagem Lixeira(string unidade = null)
        {
            var i = new SHQUERYRBINFO(); i.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
            int r = SHQueryRecycleBin(unidade, ref i);
            if (r != 0) throw new Win32Exception(r);
            return new Contagem { Bytes = i.Tamanho, Arquivos = i.Itens };
        }
        public static void EsvaziarLixeira()
        {
            int r = SHEmptyRecycleBin(IntPtr.Zero, null, 7);   // sem perguntar, sem janela, sem som
            if (r != 0 && Lixeira().Arquivos > 0) throw new Win32Exception(r);
        }
    }
}
