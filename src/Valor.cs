using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace OmniTune
{
    // Uma configuração do Windows que dá para ler, gravar e devolver como estava.
    // Ler() traz o valor de agora no mesmo formato, então desfazer é só gravar o que foi lido antes.
    // Campos públicos porque vão para o historico.json.
    public class Valor
    {
        public string Tipo = "";      // reg | servico | energia | hibernacao | efeito | tarefa | autochk
        public string Alvo = "";      // chave do registro, nome do serviço, da tarefa ou do efeito
        public string Nome = "";      // nome do valor no registro
        public string Dado = "";
        public string Especie = "";   // tipo do valor no registro (DWord, String...)
        public bool Existe = true;    // falso = o valor não existia (desfazer apaga)

        public const string Maximo = "MAXIMO";   // plano Desempenho Máximo, seja qual for o GUID dele neste PC

        public static Valor Reg(string chave, string nome, int dado) { return new Valor { Tipo = "reg", Alvo = chave, Nome = nome, Dado = dado.ToString(), Especie = "DWord" }; }
        public static Valor Reg(string chave, string nome, byte[] dado) { return new Valor { Tipo = "reg", Alvo = chave, Nome = nome, Dado = Convert.ToBase64String(dado), Especie = "Binary" }; }
        public static Valor De(string tipo, string alvo, string dado) { return new Valor { Tipo = tipo, Alvo = alvo, Dado = dado }; }

        public bool MesmoLugar(Valor o) { return Tipo == o.Tipo && string.Equals(Alvo, o.Alvo, StringComparison.OrdinalIgnoreCase) && string.Equals(Nome, o.Nome, StringComparison.OrdinalIgnoreCase); }

        public bool Igual(Valor o)
        {
            if (!MesmoLugar(o) || Existe != o.Existe) return false;
            if (!Existe) return true;
            if (Tipo == "energia" && (Dado == Maximo || o.Dado == Maximo))
                return (Dado == Maximo || Energia.EhMaximo(Dado)) && (o.Dado == Maximo || Energia.EhMaximo(o.Dado));
            return Especie == o.Especie && string.Equals(Dado, o.Dado, Tipo == "reg" ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }

        public override string ToString()
        {
            if (!Existe) return "padrão do Windows";
            switch (Tipo)
            {
                case "energia": return Dado == Maximo ? "Desempenho Máximo" : Energia.Nome(Dado);
                case "servico": return Dado == "auto" ? "automático" : Dado == "delayed-auto" ? "automático (atrasado)" : Dado == "demand" ? "manual" : "desativado";
                case "autochk": return Dado == "1" ? "agendada" : "não agendada";
                case "hibernacao": case "efeito": case "tarefa": return Dado == "1" ? "ligado" : "desligado";
            }
            return Especie == "Binary" ? "(dados)" : Dado;
        }

        // ---------------------------------------------------------------- registro
        static RegistryKey Raiz(string chave, out string resto)
        {
            int i = chave.IndexOf('\\');
            resto = chave.Substring(i + 1);
            switch (chave.Substring(0, i))
            {
                case "HKCU": return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
                case "HKLM": return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            }
            throw new ArgumentException("Chave desconhecida: " + chave);
        }

        public static object LerReg(string chave, string nome)
        {
            string r;
            using (var b = Raiz(chave, out r)) using (var k = b.OpenSubKey(r)) return k == null ? null : k.GetValue(nome, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
        public static int LerInt(string chave, string nome, int padrao)
        {
            var v = LerReg(chave, nome);
            return v is int ? (int)v : padrao;
        }

        // ---------------------------------------------------------------- ler
        public Valor Ler()
        {
            var v = new Valor { Tipo = Tipo, Alvo = Alvo, Nome = Nome };
            switch (Tipo)
            {
                case "reg":
                    string r;
                    using (var b = Raiz(Alvo, out r))
                    using (var k = b.OpenSubKey(r))
                    {
                        var o = k == null ? null : k.GetValue(Nome, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (o == null) { v.Existe = false; return v; }
                        var kind = k.GetValueKind(Nome);
                        v.Especie = kind.ToString();
                        if (kind == RegistryValueKind.DWord || kind == RegistryValueKind.QWord) v.Dado = Convert.ToString(o, CultureInfo.InvariantCulture);
                        else if (kind == RegistryValueKind.String || kind == RegistryValueKind.ExpandString) v.Dado = (string)o;
                        else if (kind == RegistryValueKind.Binary) v.Dado = Convert.ToBase64String((byte[])o);
                        else throw new Exception("Tipo de valor que não sei devolver depois: " + Alvo + "\\" + Nome);
                    }
                    return v;
                case "servico":
                    var chave = @"HKLM\SYSTEM\CurrentControlSet\Services\" + Alvo;
                    int ini = LerInt(chave, "Start", -1);
                    if (ini < 2 || ini > 4) throw new Exception("O serviço " + Alvo + " não existe ou não pode ser mudado.");
                    v.Dado = ini == 2 ? (LerInt(chave, "DelayedAutostart", 0) == 1 ? "delayed-auto" : "auto") : ini == 3 ? "demand" : "disabled";
                    return v;
                case "energia": v.Dado = Energia.Ativo(); return v;
                case "hibernacao":
                    const string p = @"HKLM\SYSTEM\CurrentControlSet\Control\Power";
                    v.Dado = LerInt(p, "HibernateEnabled", LerInt(p, "HibernateEnabledDefault", 1)) == 0 ? "0" : "1";
                    return v;
                case "efeito": v.Dado = Efeitos.Ler(Alvo) ? "1" : "0"; return v;
                case "autochk": v.Dado = LinhasAutochk().Any(DesteDisco) ? "1" : "0"; return v;
                case "tarefa": v.Dado = Agendador.Ligada(Alvo) ? "1" : "0"; return v;
            }
            throw new ArgumentException("Tipo desconhecido: " + Tipo);
        }

        // ---------------------------------------------------------------- gravar
        public void Gravar()
        {
            // Última trava da simulação: mesmo que algum botão escape, nada é gravado
            if (App.Simular) throw new InvalidOperationException("Na simulação nada é alterado.");
            switch (Tipo)
            {
                case "reg": GravarReg(); break;
                case "servico": Rodar("sc.exe", "config \"" + Alvo + "\" start= " + Dado); break;
                case "energia": Energia.Ativar(Dado); break;
                case "hibernacao": Rodar("powercfg.exe", "/hibernate " + (Dado == "1" ? "on" : "off")); break;
                case "efeito": Efeitos.Gravar(Alvo, Dado == "1"); break;
                case "autochk": GravarAutochk(); break;
                case "tarefa": Agendador.Definir(Alvo, Dado == "1"); break;
                default: throw new ArgumentException("Tipo desconhecido: " + Tipo);
            }
            App.Log("Gravado: " + Tipo + " " + Alvo + (Nome == "" ? "" : "\\" + Nome) + " = " + this);
        }

        void GravarReg()
        {
            string r;
            using (var b = Raiz(Alvo, out r))
            {
                if (!Existe)
                {
                    using (var k = b.OpenSubKey(r, true)) if (k != null) k.DeleteValue(Nome, false);
                    return;
                }
                var tipo = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), Especie);
                object o = Dado;
                if (tipo == RegistryValueKind.DWord) o = int.Parse(Dado, CultureInfo.InvariantCulture);
                else if (tipo == RegistryValueKind.QWord) o = long.Parse(Dado, CultureInfo.InvariantCulture);
                else if (tipo == RegistryValueKind.Binary) o = Convert.FromBase64String(Dado);
                using (var k = b.CreateSubKey(r)) k.SetValue(Nome, o, tipo);
            }
        }

        // ---------------------------------------------------------------- verificação de disco ao ligar o PC
        public static string Sessao = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager";   // os testes apontam para uma chave falsa
        static string[] LinhasAutochk() { return LerReg(Sessao, "BootExecute") as string[] ?? new string[0]; }
        bool DesteDisco(string linha)
        {
            return linha.IndexOf("autochk", StringComparison.OrdinalIgnoreCase) >= 0 && linha.TrimEnd().EndsWith(@"\??\" + Alvo + ":", StringComparison.OrdinalIgnoreCase);
        }
        public const string Respostas = "(echo S&echo Y&echo S&echo Y)";
        void GravarAutochk()
        {
            if (Dado == "1")
            {
                // Quem agenda é o próprio chkdsk. Ele pergunta no idioma do Windows: S em português, Y em inglês (a letra errada é só perguntada de novo).
                // As respostas vão pelo cmd: pela entrada do .NET, uma marca invisível do UTF-8 pode chegar antes do S.
                string saida = "";
                Sistema.AoVivo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c \"" + Respostas + "|\"" + Path.Combine(Environment.SystemDirectory, "chkdsk.exe") + "\" " + Alvo + ": /f\"", (x, p) => { if (x.Trim() != "") saida = x.Trim(); }, null);
                if (!LinhasAutochk().Any(DesteDisco)) throw new Exception("O Windows não agendou a verificação. " + saida);
                return;
            }
            // Tira só a linha deste disco; as outras são do Windows ou de outros programas
            var l = LinhasAutochk(); var ficam = l.Where(x => !DesteDisco(x)).ToArray();
            if (ficam.Length == l.Length) return;
            string r;
            using (var b = Raiz(Sessao, out r)) using (var k = b.OpenSubKey(r, true)) k.SetValue("BootExecute", ficam, RegistryValueKind.MultiString);
        }

        static void Rodar(string exe, string args)
        {
            string saida = "";
            int cod = Sistema.Executar(Path.Combine(Environment.SystemDirectory, exe), args, x => { if (x.Trim() != "") saida = x.Trim(); }, 60);
            if (cod != 0) throw new Exception("O Windows recusou a mudança (código " + cod + "). " + saida);
        }
    }

    // ---------------------------------------------------------------- planos de energia
    public static class Energia
    {
        public const string Alto = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        const string ModeloMaximo = "e9a42b02-d5df-448d-aa00-03f14749eb61";
        const string Nosso = "0a17e1fe-6f6d-4e69-9475-6e6500000001";   // GUID fixo: o OmniTune nunca cria mais de um

        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr k, out IntPtr g);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr k, ref Guid g);
        [DllImport("powrprof.dll")] static extern uint PowerEnumerate(IntPtr k, IntPtr e, IntPtr s, uint acesso, uint i, ref Guid g, ref uint tam);
        [DllImport("powrprof.dll")] static extern uint PowerReadFriendlyName(IntPtr k, ref Guid g, IntPtr s, IntPtr c, byte[] b, ref uint tam);
        [DllImport("powrprof.dll")] static extern uint PowerDeleteScheme(IntPtr k, ref Guid g);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        public static string Ativo()
        {
            IntPtr p;
            uint r = PowerGetActiveScheme(IntPtr.Zero, out p);
            if (r != 0) throw new Exception("Não foi possível ler o plano de energia (código " + r + ").");
            try { return ((Guid)Marshal.PtrToStructure(p, typeof(Guid))).ToString(); } finally { LocalFree(p); }
        }

        public static List<string> Todos()
        {
            var l = new List<string>();
            for (uint i = 0; i < 200; i++)
            {
                var g = Guid.Empty; uint t = 16;
                if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16, i, ref g, ref t) != 0) break;
                l.Add(g.ToString());
            }
            return l;
        }

        public static string Nome(string guid)
        {
            Guid g; uint t = 1024; var b = new byte[t];
            if (!Guid.TryParse(guid, out g) || PowerReadFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, b, ref t) != 0 || t < 2) return "Plano sem nome";
            var n = Encoding.Unicode.GetString(b, 0, (int)t).TrimEnd('\0');
            return n == "" ? "Plano sem nome" : n;
        }

        public static bool EhMaximo(string guid)
        {
            if (guid == Nosso || guid == ModeloMaximo) return true;
            var n = Nome(guid);
            return n.IndexOf("Desempenho Máximo", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Ultimate Performance", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static void Ativar(string guid)
        {
            if (guid == Valor.Maximo) guid = Todos().FirstOrDefault(EhMaximo) ?? Nosso;   // aproveita um que já exista
            if (guid == Nosso && !Todos().Contains(Nosso))
            {
                int cod = Sistema.Executar(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "-duplicatescheme " + ModeloMaximo + " " + Nosso, null, 30);
                if (cod != 0) throw new Exception("Este Windows não oferece o plano Desempenho Máximo.");
            }
            var g = new Guid(guid);
            uint r = PowerSetActiveScheme(IntPtr.Zero, ref g);
            if (r != 0) throw new Exception("O Windows não aceitou o plano de energia (código " + r + ").");
            // O plano criado pelo OmniTune sai da lista quando deixa de ser usado
            if (guid != Nosso && Todos().Contains(Nosso)) { var n = new Guid(Nosso); PowerDeleteScheme(IntPtr.Zero, ref n); }
        }
    }

    // ---------------------------------------------------------------- efeitos visuais, pela função oficial do Windows (vale na hora)
    public static class Efeitos
    {
        [StructLayout(LayoutKind.Sequential)] struct ANIMACAO { public uint Tam; public int Ligada; }
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)] static extern bool SpiLer(uint a, uint b, ref int v, uint f);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)] static extern bool SpiGravar(uint a, uint b, IntPtr v, uint f);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)] static extern bool SpiAnim(uint a, uint b, ref ANIMACAO v, uint f);

        // código de leitura de cada efeito; o de gravação é sempre o seguinte
        static readonly Dictionary<string, uint> codigos = new Dictionary<string, uint> { { "menus", 0x1002 }, { "listas suspensas", 0x1004 }, { "rolagem suave", 0x1006 }, { "seleção", 0x1014 }, { "dicas", 0x1016 } };
        public static readonly string[] Nomes = { "janelas", "menus", "listas suspensas", "rolagem suave", "seleção", "dicas" };

        public static bool Ler(string nome)
        {
            bool ok; int v = 0;
            if (nome == "janelas") { var a = Nova(false); ok = SpiAnim(0x48, a.Tam, ref a, 0); v = a.Ligada; }
            else ok = SpiLer(codigos[nome], 0, ref v, 0);
            if (!ok) throw new Exception("Não foi possível ler o efeito: " + nome);
            return v != 0;
        }
        public static void Gravar(string nome, bool ligar)
        {
            bool ok;   // 3 = guarda no perfil e avisa os programas abertos
            if (nome == "janelas") { var a = Nova(ligar); ok = SpiAnim(0x49, a.Tam, ref a, 3); }
            else ok = SpiGravar(codigos[nome] + 1, 0, new IntPtr(ligar ? 1 : 0), 3);
            if (!ok) throw new Exception("O Windows não aceitou mudar o efeito: " + nome);
        }
        static ANIMACAO Nova(bool l) { return new ANIMACAO { Tam = 8, Ligada = l ? 1 : 0 }; }
    }

    // ---------------------------------------------------------------- tarefas que rodam ao entrar no Windows
    public class TarefaLogon { public string Caminho, Nome, Comando, Autor; public bool Ligada; }

    public static class Agendador
    {
        static dynamic Servico()
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            s.Connect();
            return s;
        }
        public static bool Ligada(string caminho) { return (bool)Servico().GetFolder("\\").GetTask(caminho).Enabled; }
        public static void Definir(string caminho, bool ligar) { dynamic t = Servico().GetFolder("\\").GetTask(caminho); t.Enabled = ligar; }

        // Fora da pasta \Microsoft: aquelas são do próprio Windows e não devem ser mexidas por aqui
        public static List<TarefaLogon> DeLogon()
        {
            var l = new List<TarefaLogon>();
            try { Juntar(Servico().GetFolder("\\"), l); } catch (Exception ex) { App.Log("Agendador: " + ex.Message); }
            return l;
        }
        static void Juntar(dynamic pasta, List<TarefaLogon> l)
        {
            foreach (dynamic t in pasta.GetTasks(1))
                try
                {
                    bool logon = false;
                    foreach (dynamic g in t.Definition.Triggers) if ((int)g.Type == 9 && (bool)g.Enabled) logon = true;
                    if (!logon) continue;
                    string cmd = "";
                    foreach (dynamic a in t.Definition.Actions) if ((int)a.Type == 0 && cmd == "") cmd = "\"" + ((string)a.Path ?? "").Trim('"') + "\" " + (string)a.Arguments;
                    l.Add(new TarefaLogon { Caminho = (string)t.Path, Nome = (string)t.Name, Comando = cmd.Trim(), Autor = (string)t.Definition.RegistrationInfo.Author ?? "", Ligada = (bool)t.Enabled });
                }
                catch (Exception ex) { App.Log("Tarefa: " + ex.Message); }
            foreach (dynamic f in pasta.GetFolders(0)) if (!string.Equals((string)f.Path, "\\Microsoft", StringComparison.OrdinalIgnoreCase)) Juntar(f, l);
        }
    }
}
