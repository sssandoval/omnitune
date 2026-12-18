using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;

namespace OmniTune
{
    public class Resultado
    {
        public string Tipo = "ok", Texto = "";   // ok | aviso
        public static Resultado Ok(string t) { return new Resultado { Texto = t }; }
        public static Resultado Aviso(string t) { return new Resultado { Tipo = "aviso", Texto = t }; }
    }

    public class Reparo
    {
        public string Id, Grupo, Nome, Faz, Aviso = "", Botao = "Reparar", Glifo;
        public string Confirmar;                       // pergunta antes de começar; null = não precisa
        public Func<Execucao, Resultado> Fazer;
    }

    // Um reparo em andamento: roda os comandos e entrega a saída linha a linha
    public class Execucao
    {
        public Tarefa T;
        public Action<string, bool> Saida;             // texto, e se ele ainda vai ser trocado pelo próximo (linha de progresso)
        readonly StringBuilder tudo = new StringBuilder();
        public string Tudo { get { return tudo.ToString(); } }

        public void Escrever(string texto, bool parcial = false)
        {
            if (!parcial) tudo.AppendLine(texto);
            if (Saida != null) Saida(texto, parcial);
        }

        // O único caminho dos comandos: na simulação só mostra o que rodaria
        public int Rodar(string exe, string args, string progresso, bool unicode = false)
        {
            T.Conferir();
            Escrever("> " + Path.GetFileNameWithoutExtension(exe) + " " + args);
            if (App.Simular) { Escrever("Simulação: o comando não foi executado."); return 0; }
            T.Progresso(-1, progresso);
            int cod = Sistema.AoVivo(Path.Combine(Environment.SystemDirectory, exe), args, (x, parcial) =>
            {
                Escrever(x, parcial);
                int p = Porcento(x);
                if (p >= 0) T.Progresso(p, progresso + ": " + p + "%");
            }, () => T.Cancelada, unicode);
            App.Log(exe + " " + args + ": código " + cod);
            T.Conferir();
            return cod;
        }

        // O último da linha: o chkdsk mostra o da etapa e depois o total
        public static int Porcento(string linha)
        {
            var m = Regex.Matches(linha, @"(\d{1,3})(?:[.,]\d+)?\s?%");
            if (m.Count == 0) return -1;
            int p = int.Parse(m[m.Count - 1].Groups[1].Value);
            return p <= 100 ? p : -1;
        }
    }

    public static class Reparos
    {
        const string Windows = "Arquivos do Windows", Rede = "Rede", Aparencia = "Explorer e impressão", Disco = "Disco";
        static string Letra { get { return Locais.Disco.Substring(0, 1); } }

        public static List<Reparo> Todos()
        {
            var l = new List<Reparo>
            {
                new Reparo { Id = "sfc", Grupo = Windows, Nome = "Verificar os arquivos do Windows", Glifo = "\uE9D5", Botao = "Verificar",
                    Faz = "Procura arquivos do sistema estragados e troca pelos originais. Costuma levar de 5 a 20 minutos.", Aviso = "Pode pedir para reiniciar.", Fazer = Sfc },
                new Reparo { Id = "dism", Grupo = Windows, Nome = "Reparar a base do Windows", Glifo = "\uE90F",
                    Faz = "Conserta as cópias originais que a verificação acima usa. Faça se ela não conseguir corrigir tudo e depois verifique de novo.", Aviso = "Precisa de internet e pode passar de 20 minutos. É normal parecer parado por um tempo.", Fazer = Dism },
                new Reparo { Id = "conexao", Grupo = Rede, Nome = "Renovar a conexão", Glifo = "\uE72C", Botao = "Renovar",
                    Faz = "Limpa os endereços de sites guardados e pede um novo IP ao roteador. Tente primeiro quando um site não abre.", Aviso = "A internet pode piscar por alguns segundos.", Fazer = Conexao },
                new Reparo { Id = "rede", Grupo = Rede, Nome = "Redefinir a rede", Glifo = "\uE774", Botao = "Redefinir",
                    Faz = "Volta a base de rede do Windows (Winsock) ao padrão e limpa o DNS. Para quando a internet falha em tudo.", Aviso = "Precisa reiniciar. VPN e alguns antivírus podem precisar ser reinstalados.",
                    Confirmar = "Isto volta a base de rede do Windows ao padrão e não tem Desfazer. VPNs e alguns antivírus podem precisar ser reinstalados.\n\nO PC precisa reiniciar depois.", Fazer = RedeTotal },
                new Reparo { Id = "explorer", Grupo = Aparencia, Nome = "Reiniciar o Explorer", Glifo = "\uE8B7", Botao = "Reiniciar",
                    Faz = "Para quando a barra de tarefas, o menu Iniciar ou as pastas travam.", Aviso = "Fecha as pastas abertas. Seus programas continuam.", Fazer = Explorer },
                new Reparo { Id = "icones", Grupo = Aparencia, Nome = "Restaurar ícones e miniaturas", Glifo = "\uEB9F", Botao = "Restaurar",
                    Faz = "Apaga as cópias guardadas de ícones e miniaturas. O Windows cria de novo.", Aviso = "Reinicia o Explorer. As miniaturas demoram um pouco na primeira vez.", Fazer = Icones },
                new Reparo { Id = "impressao", Grupo = Aparencia, Nome = "Limpar a fila de impressão", Glifo = "\uE749", Botao = "Limpar",
                    Faz = "Remove documentos presos que impedem a impressora de imprimir.", Aviso = "O que está esperando para imprimir precisa ser enviado de novo.",
                    Confirmar = "Todos os documentos que estão esperando para imprimir saem da fila e precisam ser enviados de novo.", Fazer = Impressao }
            };
            foreach (var d in DriveInfo.GetDrives().Where(Serve))
            {
                var u = d.Name.TrimEnd('\\');
                l.Add(new Reparo { Id = "disco-" + u[0], Grupo = Disco, Nome = "Verificar o disco " + u, Glifo = "\uEDA2", Botao = "Verificar",
                    Faz = "Procura erros com o Windows ligado e já conserta os simples.", Aviso = "Pode levar vários minutos. Dá para continuar usando o PC, um pouco mais lento.", Fazer = x => VerificarDisco(x, u) });
            }
            return l;
        }

        static bool Serve(DriveInfo d) { try { return d.DriveType == DriveType.Fixed && d.IsReady && d.DriveFormat == "NTFS"; } catch { return false; } }

        // Roda, anota no Histórico e devolve o que dizer. Nada daqui tem "valor anterior": são consertos, não ajustes.
        public static Resultado Executar(Reparo r, Execucao x)
        {
            var res = r.Fazer(x);
            if (App.Simular) return new Resultado { Texto = "Simulação: nada foi mudado." };
            Historico.Registrar("reparo", r.Nome, res.Texto);
            return res;
        }

        // ---------------------------------------------------------------- arquivos do Windows
        static Resultado Sfc(Execucao x)
        {
            int cod = x.Rodar("sfc.exe", "/scannow", "Verificando os arquivos do Windows", true);
            return App.Simular ? Resultado.Ok("") : LerSfc(x.Tudo, cod);
        }

        // O código de saída do sfc não é documentado; as frases são as do próprio Windows, em português e inglês
        public static Resultado LerSfc(string saida, int cod)
        {
            var t = Regex.Replace(saida, @"\s+", " ").ToLowerInvariant();
            Func<string[], bool> tem = f => f.Any(t.Contains);
            if (tem(new[] { "metadados do componente", "component metadata", "/cleanup-image" })) return Resultado.Aviso("A base do Windows está com defeito. Use \"Reparar a base do Windows\" e depois verifique de novo.");
            if (tem(new[] { "não conseguiu corrigir", "não pôde corrigir", "unable to fix" })) return Resultado.Aviso("Há arquivos estragados que não deu para corrigir. Use \"Reparar a base do Windows\" e depois verifique de novo.");
            if (tem(new[] { "reparou com êxito", "successfully repaired" })) return Resultado.Ok("Arquivos estragados foram encontrados e corrigidos. Reinicie o PC para terminar.");
            if (tem(new[] { "nenhuma violação de integridade", "did not find any integrity violations" })) return Resultado.Ok("Nenhum arquivo do Windows está com problema.");
            if (tem(new[] { "reparo de sistema pendente", "repair pending" })) return Resultado.Aviso("Há um reparo esperando o PC reiniciar. Reinicie e verifique de novo.");
            if (tem(new[] { "outro serviço ou operação", "another servicing" })) return Resultado.Aviso("O Windows está instalando ou reparando outra coisa. Espere terminar e tente de novo.");
            if (tem(new[] { "número máximo de arquivos", "maximum number of files" })) return Resultado.Aviso("Parte foi corrigida. Reinicie o PC e verifique de novo para terminar.");
            return Resultado.Aviso("A verificação não terminou como esperado (código " + cod + "). Veja a saída.");
        }

        static Resultado Dism(Execucao x) { return LerDism(x.Rodar("dism.exe", "/Online /Cleanup-Image /RestoreHealth", "Reparando a base do Windows")); }

        public static Resultado LerDism(int cod)
        {
            switch (unchecked((uint)cod))
            {
                case 0: return Resultado.Ok("A base do Windows está em ordem. Se a verificação de arquivos tinha falhado, rode de novo.");
                case 3010: return Resultado.Ok("Reparo feito. Reinicie o PC para terminar.");
                case 0x800F081F: case 0x800F0906: case 0x800F0907: case 0x800F0954: return Resultado.Aviso("O Windows não conseguiu baixar os arquivos originais. Confira a internet e o Windows Update e tente de novo.");
                case 0x800F0806: case 0x800F082F: return Resultado.Aviso("Há uma atualização esperando o PC reiniciar. Reinicie e tente de novo.");
            }
            return Resultado.Aviso("O reparo não terminou (código 0x" + cod.ToString("X8") + "). Reinicie o PC e tente de novo.");
        }

        // ---------------------------------------------------------------- rede
        static Resultado Conexao(Execucao x)
        {
            int dns = x.Rodar("ipconfig.exe", "/flushdns", "Limpando o DNS");
            // Só /renew: com /release antes, cancelar no meio deixaria o PC sem internet
            int ip = x.Rodar("ipconfig.exe", "/renew", "Pedindo um novo IP");
            if (dns != 0) return Resultado.Aviso("Não foi possível limpar o DNS. Veja a saída.");
            // O ipconfig também reclama de placas desconectadas e de IP fixo, o que não é defeito
            return ip == 0 ? Resultado.Ok("DNS limpo e IP renovado.") : Resultado.Aviso("DNS limpo. Alguma placa de rede não renovou o IP, o que é normal se ela está desconectada ou usa IP fixo.");
        }

        static Resultado RedeTotal(Execucao x)
        {
            x.Rodar("ipconfig.exe", "/flushdns", "Limpando o DNS");
            int cod = x.Rodar("netsh.exe", "winsock reset", "Redefinindo a rede");
            return cod == 0 ? Resultado.Ok("Rede redefinida. Reinicie o PC para terminar.") : Resultado.Aviso("O Windows não conseguiu redefinir a rede (código " + cod + "). Veja a saída.");
        }

        // ---------------------------------------------------------------- Explorer e impressão
        static Resultado Explorer(Execucao x)
        {
            x.Escrever("Fechando e abrindo o Explorer");
            if (App.Simular) return Resultado.Ok("");
            Sistema.FecharExplorer();
            return Sistema.EsperarExplorer() ? Resultado.Ok("Explorer reiniciado.") : Resultado.Aviso("O Explorer não voltou sozinho. Aperte Ctrl + Shift + Esc e abra \"explorer\" em Executar nova tarefa.");
        }

        static Resultado Icones(Execucao x)
        {
            // É o mesmo item da Limpeza, com as mesmas travas de caminho
            var l = new Limpeza { T = x.T };
            l.Itens.RemoveAll(i => i.Id != "miniaturas");
            l.Analisar();
            x.Escrever("Cópias guardadas: " + Ui.Tamanho(l.Itens[0].Analise.Bytes));
            l.Limpar(l.Itens.ToList(), false);
            var f = l.Itens[0];
            if (f.Falhou) throw new Exception(f.Obs);
            x.Escrever((App.Simular ? "Seriam apagados: " : "Apagados: ") + f.Feito.Arquivos + " arquivos, " + Ui.Tamanho(f.Feito.Bytes));
            if (f.Feito.EmUso > 0) x.Escrever("Em uso, ficaram: " + f.Feito.EmUso);
            return Resultado.Ok("Ícones e miniaturas vão ser recriados conforme você abre as pastas.");
        }

        static Resultado Impressao(Execucao x)
        {
            var fila = Path.Combine(Locais.Windows, @"System32\spool\PRINTERS");
            if (App.Simular) { x.Escrever("Pararia o serviço de impressão, esvaziaria " + fila + " e ligaria o serviço de novo"); return Resultado.Ok(""); }
            var religar = new List<string>();
            var c = new Arquivos.Contagem();
            using (var s = new ServiceController("Spooler"))
            {
                try
                {
                    if (s.Status != ServiceControllerStatus.Stopped)
                    {
                        // Parar a impressão para junto quem depende dela (ex.: fax): todos voltam depois
                        religar.AddRange(s.DependentServices.Where(d => d.Status == ServiceControllerStatus.Running).Select(d => d.ServiceName));
                        religar.Insert(0, "Spooler");
                        x.Escrever("Parando o serviço de impressão");
                        s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                    }
                    foreach (var fim in new[] { ".spl", ".shd" })
                        c.Somar(Arquivos.Percorrer(new Alvo(fila) { Final = fim, Subpastas = false }, Arquivos.Modo.Apagar, () => false, null, null));
                    x.Escrever("Arquivos removidos da fila: " + c.Arquivos);
                }
                finally
                {
                    foreach (var nome in religar)
                        try
                        {
                            using (var d = new ServiceController(nome))
                            {
                                if (d.Status == ServiceControllerStatus.StopPending) d.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                                if (d.Status == ServiceControllerStatus.Stopped) d.Start();
                                d.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                            }
                            x.Escrever("Serviço ligado de novo: " + nome);
                        }
                        catch (Exception ex) { App.Log("Religar " + nome + ": " + ex.Message); x.Escrever("O serviço " + nome + " não voltou. Reinicie o PC."); }
                }
            }
            int sobra = (int)(c.EmUso + c.Negados);
            if (sobra > 0) return Resultado.Aviso(sobra + " arquivos da fila não puderam ser removidos. Reinicie o PC e tente de novo.");
            return Resultado.Ok(c.Arquivos == 0 ? "A fila já estava vazia. O serviço de impressão foi reiniciado." : "Fila de impressão limpa. Envie os documentos de novo.");
        }

        // ---------------------------------------------------------------- disco
        static Resultado VerificarDisco(Execucao x, string unidade)
        {
            int cod = x.Rodar("chkdsk.exe", unidade + " /scan", "Verificando o disco " + unidade);
            return LerChkdsk(cod, unidade);
        }

        public static Resultado LerChkdsk(int cod, string unidade)
        {
            if (cod == 0) return Resultado.Ok("Nenhum erro encontrado no disco " + unidade + ".");
            if (cod == 1) return Resultado.Ok("Erros encontrados e corrigidos no disco " + unidade + ".");
            bool windows = unidade.StartsWith(Letra, StringComparison.OrdinalIgnoreCase);
            return Resultado.Aviso("A verificação do disco " + unidade + " achou algo que não dá para corrigir agora, ou não terminou. Veja a saída. " +
                (windows ? "Se houver erros, ligue \"Verificar o disco do Windows ao reiniciar\"." : "Se houver erros, faça uma cópia do que é importante antes de qualquer reparo."));
        }

        // Só para o disco do Windows. Nos outros, o chkdsk poderia desmontar a unidade com arquivos abertos.
        public static Valor Agendado(bool ligar) { return Valor.De("autochk", Letra, ligar ? "1" : "0"); }
        public static bool EstaAgendado { get { return Agendado(true).Ler().Dado == "1"; } }
        public static string Agendar(bool ligar)
        {
            return Ajustes.Mudar("reparo", "autochk", ligar ? "Verificar o disco " + Letra + ": ao reiniciar" : "Não verificar o disco " + Letra + ": ao reiniciar", new List<Valor> { Agendado(ligar) });
        }
    }
}
