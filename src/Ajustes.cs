using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace OmniTune
{
    public class Ajuste
    {
        public string Id, Nome, Faz, Ganho, Risco;
        public bool Recomendado, Maximo, Reiniciar;
        public string Grupo = "";                    // só um do mesmo grupo pode ser marcado
        public Func<string> Indisponivel;            // devolve o motivo, ou null se dá para usar
        public Func<List<Valor>> Alvo;               // o que precisa ficar diferente; lista vazia = já está assim

        public List<Valor> Faltando() { return Alvo().Where(v => !v.Ler().Igual(v)).ToList(); }
    }

    public static class Ajustes
    {
        const string GameBar = @"HKCU\Software\Microsoft\GameBar", Dvr = @"HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR",
            Video = @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", Coleta = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection",
            Servicos = @"HKLM\SYSTEM\CurrentControlSet\Services\";

        static List<Valor> Lista(params Valor[] v) { return v.ToList(); }

        // Só quem está em automático muda; manual e desativado já não abrem com o Windows
        static List<Valor> ParaManual(params string[] nomes)
        {
            return nomes.Where(n => Valor.LerInt(Servicos + n, "Start", -1) == 2).Select(n => Valor.De("servico", n, "demand")).ToList();
        }

        public static List<Ajuste> Todos()
        {
            return new List<Ajuste>
            {
                new Ajuste { Id = "energia-alto", Nome = "Plano de energia: Alto desempenho", Grupo = "energia", Recomendado = true,
                    Faz = "Deixa o processador responder mais rápido, sem reduzir tanto a velocidade.", Ganho = "Pequeno, em jogos e tarefas pesadas.", Risco = "Gasta um pouco mais de energia. Em notebook, a bateria dura menos.",
                    Indisponivel = () => Energia.Todos().Contains(Energia.Alto) ? null : "Este Windows não tem o plano Alto desempenho.",
                    // Quem já está no Máximo não precisa descer para o Alto
                    Alvo = () => Energia.EhMaximo(Energia.Ativo()) ? Lista() : Lista(Valor.De("energia", "", Energia.Alto)) },
                new Ajuste { Id = "energia-max", Nome = "Plano de energia: Desempenho Máximo", Grupo = "energia", Maximo = true,
                    Faz = "Como o Alto desempenho, mas sem nenhuma economia de energia.", Ganho = "Muito pequeno sobre o Alto desempenho.", Risco = "Mais consumo e calor, mesmo com o PC parado.",
                    Alvo = () => Lista(Valor.De("energia", "", Valor.Maximo)) },
                new Ajuste { Id = "modo-jogo", Nome = "Modo de Jogo do Windows", Recomendado = true, Maximo = true,
                    Faz = "O Windows dá prioridade ao jogo e segura atualizações enquanto você joga.", Ganho = "Menos travadinhas durante o jogo.", Risco = "Nenhum conhecido na maioria dos jogos.",
                    // Sem valor gravado, o Windows já usa ligado
                    Alvo = () => Valor.LerInt(GameBar, "AutoGameModeEnabled", 1) == 0 ? Lista(Valor.Reg(GameBar, "AutoGameModeEnabled", 1)) : Lista() },
                new Ajuste { Id = "gravacao", Nome = "Desligar a gravação em segundo plano", Recomendado = true, Maximo = true,
                    Faz = "A Xbox Game Bar para de gravar o tempo todo enquanto você joga.", Ganho = "Alivia a placa de vídeo e o disco.", Risco = "Você perde o \"gravar o que acabou de acontecer\". Gravar na hora continua funcionando.",
                    Alvo = () => Valor.LerInt(Dvr, "HistoricalCaptureEnabled", 0) == 1 ? Lista(Valor.Reg(Dvr, "HistoricalCaptureEnabled", 0)) : Lista() },
                new Ajuste { Id = "hags", Nome = "Agendamento de GPU por hardware", Reiniciar = true,
                    Faz = "A placa de vídeo passa a organizar a própria fila de trabalho.", Ganho = "Varia por jogo: pode ajudar, não mudar nada ou atrapalhar.", Risco = "Em algumas placas causa travamentos. Teste nos seus jogos e desfaça se piorar.",
                    Indisponivel = () => Hags.Suportado ? null : "Sua placa de vídeo ou o driver atual não oferece este recurso.",
                    Alvo = () => Hags.Ligado && Valor.LerInt(Video, "HwSchMode", 2) == 2 ? Lista() : Lista(Valor.Reg(Video, "HwSchMode", 2)) },
                new Ajuste { Id = "telemetria", Nome = "Telemetria no mínimo", Recomendado = true, Maximo = true, Reiniciar = true,
                    Faz = "O Windows envia à Microsoft só os dados obrigatórios, e o serviço de coleta deixa de abrir sozinho.", Ganho = "Menos atividade de disco e rede em segundo plano.", Risco = "Em Configurações aparece \"gerenciado pela organização\". Isso é esperado.",
                    Alvo = () =>
                    {
                        var l = ParaManual("DiagTrack");
                        // 1 é o mínimo no Home e no Pro; quem já está em 0 ou 1 fica como está
                        if (Valor.LerInt(Coleta, "AllowTelemetry", 3) > 1) l.Add(Valor.Reg(Coleta, "AllowTelemetry", 1));
                        return l;
                    } },
                new Ajuste { Id = "servicos", Nome = "Serviços pouco usados em manual", Recomendado = true, Maximo = true, Reiniciar = true,
                    Faz = "Mapas offline, fax, demonstração de loja e mensagens da operadora só abrem se algo precisar deles.", Ganho = "Pequeno: menos coisas abertas ao ligar o PC.", Risco = "Baixo. Nenhum é desativado.",
                    Alvo = () => ParaManual("dmwappushservice", "MapsBroker", "RetailDemo", "Fax") },
                new Ajuste { Id = "segundo-plano", Nome = "Apps da Loja em segundo plano", Maximo = true,
                    Faz = "Impede apps da Microsoft Store de rodar quando estão fechados.", Ganho = "Libera um pouco de memória.", Risco = "Avisos de Email, Calendário e Alarmes podem não aparecer.",
                    Indisponivel = () => App.EhWindows11 ? "No Windows 11 isso é escolhido em cada app, nas Configurações." : null,
                    Alvo = () => Lista(Valor.Reg(@"HKCU\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1)) },
                new Ajuste { Id = "efeitos", Nome = "Menos efeitos visuais", Maximo = true,
                    Faz = "Desliga animações de janelas, menus, listas e barra de tarefas. Letras suavizadas e miniaturas continuam.", Ganho = "O Windows parece mais rápido. Não muda os jogos.", Risco = "Só aparência. A barra de tarefas muda depois de sair e entrar na conta.",
                    Alvo = () => Efeitos.Nomes.Select(n => Valor.De("efeito", n, "0"))
                        .Concat(Lista(Valor.Reg(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0))).ToList() },
                new Ajuste { Id = "hibernacao", Nome = "Desligar a hibernação",
                    Faz = "Apaga o arquivo que guarda a memória ao hibernar." + TamanhoHibernacao(), Ganho = "Libera espaço no disco do Windows.", Risco = "Desliga também a Inicialização rápida: o PC pode demorar mais para ligar.",
                    Alvo = () => Lista(Valor.De("hibernacao", "", "0")) }
            };
        }

        static string TamanhoHibernacao()
        {
            try { long b = new FileInfo(Path.Combine(Locais.Disco, "hiberfil.sys")).Length; return b > 0 ? " Hoje ele ocupa " + Ui.Tamanho(b) + "." : ""; }
            catch { return ""; }
        }

        // Aplica um por um. Se um falhar no meio, volta o que ele já tinha mudado e segue para o próximo.
        public static List<string> Aplicar(IEnumerable<Ajuste> escolhidos, Tarefa t)
        {
            var linhas = new List<string>(); var l = escolhidos.ToList();
            for (int i = 0; i < l.Count; i++)
            {
                if (t.Cancelada) { linhas.Add("Cancelado antes de: " + l[i].Nome); break; }
                t.Progresso(100.0 * i / l.Count, (App.Simular ? "Simulando: " : "Aplicando: ") + l[i].Nome);
                try { linhas.Add(Aplicar(l[i])); }
                catch (Exception ex) { App.Log("Ajuste " + l[i].Id + ": " + ex); linhas.Add("Não deu certo: " + l[i].Nome + ". " + ex.Message); }
            }
            return linhas;
        }

        static string Aplicar(Ajuste a)
        {
            var motivo = a.Indisponivel == null ? null : a.Indisponivel();
            if (motivo != null) return a.Nome + ": " + motivo;
            var novos = a.Faltando();
            if (novos.Count == 0) return a.Nome + ": já estava assim.";
            return Mudar("ajuste", a.Id, a.Nome, novos) + (a.Reiniciar ? " Vale depois de reiniciar." : "");
        }

        static string Rotulo(Valor v) { return v.Especie == "Binary" || v.Tipo == "tarefa" || v.Alvo == "" ? "" : (v.Tipo == "reg" ? v.Nome : v.Alvo) + ": "; }
        // Os únicos dados binários que o OmniTune muda são os liga/desliga da Inicialização
        static string Texto(Valor v)
        {
            if (v.Especie != "Binary") return v.Existe || v.Alvo.IndexOf("StartupApproved", StringComparison.Ordinal) < 0 ? v.ToString() : "ligado";
            var b = Convert.FromBase64String(v.Dado);
            return b.Length == 0 || (b[0] & 1) == 0 ? "ligado" : "desligado";
        }

        // O único caminho para mudar o Windows: guarda o anterior, grava, confere e, se algo falhar, devolve.
        public static string Mudar(string tipo, string id, string nome, List<Valor> novos)
        {
            if (ModoJogo.Ativo && novos.Any(v => v.Tipo == "energia")) throw new Exception("Desligue o Modo jogo antes de mudar o plano de energia.");
            var antes = novos.Select(v => v.Ler()).ToList();
            string resumo = string.Join("; ", novos.Select((v, i) => Rotulo(v) + Texto(antes[i]) + " → " + Texto(v)));
            if (App.Simular) { App.Log("Mudaria " + nome + ": " + resumo); return nome + ": mudaria (" + resumo + ")."; }
            var reg = Historico.RegistrarMudanca(tipo, id, nome, resumo, antes);   // se não conseguir guardar, dá erro aqui e nada muda
            try
            {
                foreach (var v in novos)
                {
                    v.Gravar();
                    if (!v.Ler().Igual(v)) throw new Exception("O Windows não manteve a mudança.");
                }
            }
            catch
            {
                bool voltou = true;
                foreach (var v in Enumerable.Reverse(antes)) try { if (!v.Ler().Igual(v)) v.Gravar(); } catch (Exception ex) { voltou = false; App.Log("Voltar " + nome + ": " + ex.Message); }
                // Se não deu para voltar tudo, o registro fica no Histórico para tentar de novo
                if (voltou) Historico.Remover(reg.Id);
                throw;
            }
            return nome + ": aplicado.";
        }
    }

    // ---------------------------------------------------------------- agendamento de GPU: pergunta ao driver se existe e se está ligado
    public static class Hags
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ABRIR { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Tela; public uint Adaptador, LuidBaixo; public int LuidAlto; public uint Fonte; }
        [StructLayout(LayoutKind.Sequential)] struct PERGUNTA { public uint Adaptador; public int Tipo; public IntPtr Dados; public uint Tam; }
        [StructLayout(LayoutKind.Sequential)] struct FECHAR { public uint Adaptador; }
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int D3DKMTOpenAdapterFromGdiDisplayName(ref ABRIR a);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref PERGUNTA p);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref FECHAR f);

        static int bits = -1;
        static int Bits()
        {
            if (bits >= 0) return bits;
            int r = 0;
            try
            {
                var a = new ABRIR { Tela = System.Windows.Forms.Screen.PrimaryScreen.DeviceName };
                if (D3DKMTOpenAdapterFromGdiDisplayName(ref a) == 0)
                {
                    var m = Marshal.AllocHGlobal(4);
                    try
                    {
                        Marshal.WriteInt32(m, 0);
                        var p = new PERGUNTA { Adaptador = a.Adaptador, Tipo = 70, Dados = m, Tam = 4 };   // 70 = recursos do WDDM 2.7
                        if (D3DKMTQueryAdapterInfo(ref p) == 0) r = Marshal.ReadInt32(m);
                    }
                    finally { Marshal.FreeHGlobal(m); var f = new FECHAR { Adaptador = a.Adaptador }; D3DKMTCloseAdapter(ref f); }
                }
            }
            catch (Exception ex) { App.Log("HAGS: " + ex.Message); }
            return bits = r;
        }
        public static bool Suportado { get { return (Bits() & 1) != 0; } }
        public static bool Ligado { get { return (Bits() & 2) != 0; } }
    }

    // ---------------------------------------------------------------- ponto de restauração, um por sessão
    public static class PontoRestauracao
    {
        public static bool Resolvido;   // criado, ou a pessoa aceitou seguir sem ele

        public static bool ProtecaoLigada
        {
            get
            {
                try
                {
                    using (var b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
                    using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients"))
                    {
                        var v = k == null ? null : k.GetValue("{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}") as string[];
                        // cada linha é um disco protegido, com a letra entre parênteses: (C%3A) ou (C:)
                        return v != null && v.Any(x => x.IndexOf("(" + Locais.Disco.Substring(0, 1), StringComparison.OrdinalIgnoreCase) >= 0);
                    }
                }
                catch { return false; }
            }
        }

        static int Ultimo()
        {
            int m = 0;
            using (var b = new ManagementObjectSearcher(@"root\default", "SELECT SequenceNumber FROM SystemRestore"))
            using (var r = b.Get()) foreach (ManagementObject o in r) using (o) m = Math.Max(m, Convert.ToInt32(o["SequenceNumber"]));
            return m;
        }

        public static void Criar()
        {
            int antes = Ultimo();
            using (var c = new ManagementClass(@"root\default", "SystemRestore", null))
            {
                uint r = Convert.ToUInt32(c.InvokeMethod("CreateRestorePoint", new object[] { "OmniTune: antes dos ajustes", 12, 100 }));
                if (r != 0) throw new Exception("O Windows não criou o ponto de restauração (código " + r + ").");
            }
            // O Windows aceita só um ponto a cada 24 horas e não avisa quando ignora o pedido
            int depois = Ultimo();
            if (depois == 0) throw new Exception("O Windows não criou o ponto de restauração.");
            App.Log(depois > antes ? "Ponto de restauração criado" : "O Windows já tinha um ponto de restauração recente e usou esse");
        }
    }
}
