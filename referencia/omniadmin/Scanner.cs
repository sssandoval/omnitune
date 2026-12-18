using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace OmniAdmin
{
    public class DirNode
    {
        public string Name;
        public string Path;
        public long Size;
        public long Files;
        public long Folders;
        public long OwnFiles;
        public long OwnFilesSize;
        public DateTime Modified;
        public bool Denied;
        public DirNode Parent;
        public List<DirNode> Children = new List<DirNode>();
    }

    public class FileEntry
    {
        public string Name;
        public string Path;
        public long Size;
        public DateTime Modified;
    }

    public class ExtStat
    {
        public string Ext;
        public long Size;
        public long Count;
    }

    public class DiskScanner
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public uint ftCreationLow, ftCreationHigh;
            public uint ftAccessLow, ftAccessHigh;
            public uint ftWriteLow, ftWriteHigh;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFileExW(string lpFileName, int fInfoLevelId, out WIN32_FIND_DATA lpFindFileData,
                                                      int fSearchOp, IntPtr lpSearchFilter, int dwAdditionalFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATA lpFindFileData);

        [DllImport("kernel32.dll")]
        private static extern bool FindClose(IntPtr hFindFile);

        private static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);
        private const uint ATTR_DIRECTORY = 0x10;
        private const uint ATTR_REPARSE = 0x400;
        private const int FIND_EX_INFO_BASIC = 1;
        private const int FIND_FIRST_EX_LARGE_FETCH = 2;

        // Progresso (lido pela interface enquanto a varredura roda)
        public volatile bool Cancel;
        public volatile bool Done;
        public long FilesScanned;
        public long DirsScanned;
        public long BytesScanned;
        public long DeniedDirs;
        public volatile string Current = "";
        public string Error = "";
        public DateTime Started;
        public DateTime Finished;

        public DirNode Root;
        public int TopN = 1000;

        // Min-heap com os maiores arquivos (a raiz é o menor dos guardados)
        private FileEntry[] heap;
        private int heapCount;
        private Dictionary<string, ExtStat> exts = new Dictionary<string, ExtStat>(StringComparer.OrdinalIgnoreCase);

        public void Start(string path)
        {
            heap = new FileEntry[Math.Max(1, TopN)];
            heapCount = 0;
            Started = DateTime.Now;
            Thread t = new Thread(delegate () { Run(path); }, 64 * 1024 * 1024);
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        private void Run(string path)
        {
            try
            {
                string full = System.IO.Path.GetFullPath(path);
                DirNode root = new DirNode();
                root.Path = full;
                root.Name = full;
                try { root.Modified = Directory.GetLastWriteTime(full); } catch { }
                Root = root;
                ScanDir(root, 0);
            }
            catch (Exception ex)
            {
                Error = ex.Message;
            }
            finally
            {
                Finished = DateTime.Now;
                Done = true;
            }
        }

        private static string ToLongPath(string p)
        {
            if (p.StartsWith(@"\\?\")) return p;
            if (p.StartsWith(@"\\")) return @"\\?\UNC\" + p.Substring(2);
            return @"\\?\" + p;
        }

        private static string Combine(string dir, string name)
        {
            if (dir.EndsWith(@"\")) return dir + name;
            return dir + @"\" + name;
        }

        private static DateTime FromFileTime(uint low, uint high)
        {
            long ft = ((long)high << 32) | low;
            if (ft <= 0) return DateTime.MinValue;
            try { return DateTime.FromFileTime(ft); } catch { return DateTime.MinValue; }
        }

        private void ScanDir(DirNode node, int depth)
        {
            if (Cancel) return;
            Current = node.Path;
            string search = ToLongPath(node.Path).TrimEnd('\\') + @"\*";
            WIN32_FIND_DATA fd;
            IntPtr h = FindFirstFileExW(search, FIND_EX_INFO_BASIC, out fd, 0, IntPtr.Zero, FIND_FIRST_EX_LARGE_FETCH);
            if (h == INVALID_HANDLE)
            {
                node.Denied = true;
                Interlocked.Increment(ref DeniedDirs);
                return;
            }
            try
            {
                do
                {
                    if (Cancel) break;
                    string name = fd.cFileName;
                    if (name == "." || name == "..") continue;
                    bool isDir = (fd.dwFileAttributes & ATTR_DIRECTORY) != 0;
                    bool isReparse = (fd.dwFileAttributes & ATTR_REPARSE) != 0;
                    if (isDir)
                    {
                        // Junções/links (ex.: "Dados de Aplicativos") apontam para outras pastas: não entra para não contar em dobro
                        if (isReparse) continue;
                        DirNode child = new DirNode();
                        child.Name = name;
                        child.Path = Combine(node.Path, name);
                        child.Parent = node;
                        child.Modified = FromFileTime(fd.ftWriteLow, fd.ftWriteHigh);
                        node.Children.Add(child);
                        Interlocked.Increment(ref DirsScanned);
                        if (depth < 400) ScanDir(child, depth + 1);
                        node.Size += child.Size;
                        node.Files += child.Files;
                        node.Folders += 1 + child.Folders;
                    }
                    else
                    {
                        long size = ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                        node.Size += size;
                        node.Files++;
                        node.OwnFiles++;
                        node.OwnFilesSize += size;
                        FilesScanned++;
                        BytesScanned += size;
                        AddTop(node.Path, name, size, fd.ftWriteLow, fd.ftWriteHigh);
                        AddExt(name, size);
                    }
                } while (FindNextFileW(h, out fd));
            }
            finally
            {
                FindClose(h);
            }
        }

        private void AddExt(string name, long size)
        {
            int dot = name.LastIndexOf('.');
            string ext = (dot > 0 && dot < name.Length - 1 && name.Length - dot <= 12) ? name.Substring(dot).ToLowerInvariant() : "(sem extensão)";
            ExtStat st;
            if (!exts.TryGetValue(ext, out st))
            {
                st = new ExtStat();
                st.Ext = ext;
                exts[ext] = st;
            }
            st.Size += size;
            st.Count++;
        }

        private void AddTop(string dir, string name, long size, uint wLow, uint wHigh)
        {
            if (heapCount == heap.Length && size <= heap[0].Size) return;
            FileEntry e = new FileEntry();
            e.Name = name;
            e.Path = Combine(dir, name);
            e.Size = size;
            e.Modified = FromFileTime(wLow, wHigh);
            if (heapCount < heap.Length)
            {
                heap[heapCount] = e;
                SiftUp(heapCount);
                heapCount++;
            }
            else
            {
                heap[0] = e;
                SiftDown(0);
            }
        }

        private void SiftUp(int i)
        {
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (heap[p].Size <= heap[i].Size) break;
                FileEntry tmp = heap[p]; heap[p] = heap[i]; heap[i] = tmp;
                i = p;
            }
        }

        private void SiftDown(int i)
        {
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < heapCount && heap[l].Size < heap[m].Size) m = l;
                if (r < heapCount && heap[r].Size < heap[m].Size) m = r;
                if (m == i) break;
                FileEntry tmp = heap[m]; heap[m] = heap[i]; heap[i] = tmp;
                i = m;
            }
        }

        // Maiores arquivos encontrados (do maior para o menor)
        public List<FileEntry> GetTopFiles()
        {
            List<FileEntry> list = new List<FileEntry>();
            if (heap == null) return list;
            for (int i = 0; i < heapCount; i++) list.Add(heap[i]);
            list.Sort(delegate (FileEntry a, FileEntry b) { return b.Size.CompareTo(a.Size); });
            return list;
        }

        public List<ExtStat> GetExtensions()
        {
            List<ExtStat> list = new List<ExtStat>(exts.Values);
            list.Sort(delegate (ExtStat a, ExtStat b) { return b.Size.CompareTo(a.Size); });
            return list;
        }

        // Remove um arquivo da lista dos maiores (depois de apagado)
        public void ForgetFile(string path)
        {
            if (heap == null) return;
            List<FileEntry> keep = new List<FileEntry>();
            for (int i = 0; i < heapCount; i++)
                if (!string.Equals(heap[i].Path, path, StringComparison.OrdinalIgnoreCase)) keep.Add(heap[i]);
            heapCount = 0;
            foreach (FileEntry e in keep) { heap[heapCount] = e; SiftUp(heapCount); heapCount++; }
        }

        // Remove da lista todos os arquivos que estavam dentro de uma pasta apagada
        public void ForgetFolder(string folder)
        {
            if (heap == null) return;
            string prefix = folder.TrimEnd('\\') + @"\";
            List<FileEntry> keep = new List<FileEntry>();
            for (int i = 0; i < heapCount; i++)
                if (!heap[i].Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) keep.Add(heap[i]);
            heapCount = 0;
            foreach (FileEntry e in keep) { heap[heapCount] = e; SiftUp(heapCount); heapCount++; }
        }

        // Localiza a pasta (nó) de um caminho dentro da árvore varrida
        public DirNode FindNode(string path)
        {
            if (Root == null || string.IsNullOrEmpty(path)) return null;
            string target = path.TrimEnd('\\');
            string rootPath = Root.Path.TrimEnd('\\');
            if (string.Equals(target, rootPath, StringComparison.OrdinalIgnoreCase)) return Root;
            if (!target.StartsWith(rootPath + @"\", StringComparison.OrdinalIgnoreCase)) return null;
            string[] parts = target.Substring(rootPath.Length + 1).Split('\\');
            DirNode cur = Root;
            foreach (string part in parts)
            {
                DirNode next = null;
                foreach (DirNode c in cur.Children)
                    if (string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase)) { next = c; break; }
                if (next == null) return null;
                cur = next;
            }
            return cur;
        }

        // Atualiza os totais depois de apagar uma pasta ou arquivo
        public static void Subtract(DirNode from, long size, long files, long folders)
        {
            DirNode n = from;
            while (n != null)
            {
                n.Size -= size;
                n.Files -= files;
                n.Folders -= folders;
                if (n.Size < 0) n.Size = 0;
                n = n.Parent;
            }
        }
    }
}
