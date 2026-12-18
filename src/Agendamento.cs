using System;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;

namespace OmniTune
{
    // Limpeza automática da semana, pelo Agendador de Tarefas do Windows
    public static class Agendamento
    {
        const string Tarefa = @"OmniTune\Limpeza semanal";
        // A tarefa roda como administrador, então usa uma cópia em Arquivos de Programas: lá só administradores
        // conseguem trocar o arquivo, e ela continua funcionando se o OmniTune.exe original mudar de lugar.
        static string Copia { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"OmniTune\OmniTune.exe"); } }
        static string Schtasks { get { return Path.Combine(Environment.SystemDirectory, "schtasks.exe"); } }

        // null quando aberto pelo "Abrir sem exe"
        public static string Exe
        {
            get
            {
                var a = Assembly.GetEntryAssembly();
                return a != null && a == typeof(App).Assembly ? a.Location : null;
            }
        }

        public static bool Ativo { get { try { return Sistema.Executar(Schtasks, "/Query /TN \"" + Tarefa + "\"", null, 15, true) == 0; } catch { return false; } } }

        public static string Xml(string exe, string dia)
        {
            string sid; using (var id = WindowsIdentity.GetCurrent()) sid = id.User.Value;
            return @"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Author>OmniTune</Author><Description>Limpeza semanal do OmniTune: só itens seguros.</Description></RegistrationInfo>
  <Triggers><CalendarTrigger><StartBoundary>2026-01-01T12:00:00</StartBoundary><Enabled>true</Enabled>
    <ScheduleByWeek><DaysOfWeek><" + dia + @" /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>" + sid + @"</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT1H</ExecutionTimeLimit><Priority>7</Priority></Settings>
  <Actions Context=""Author""><Exec><Command>" + System.Security.SecurityElement.Escape(exe) + @"</Command><Arguments>--agendada</Arguments></Exec></Actions>
</Task>";
        }

        public static void Ligar(string dia)
        {
            if (Exe == null) throw new Exception("Para agendar, abra o OmniTune pelo OmniTune.exe.");
            AtualizarCopia();
            var xml = Path.Combine(Path.GetDirectoryName(Copia), "tarefa.xml");
            try
            {
                File.WriteAllText(xml, Xml(Copia, dia), Encoding.Unicode);
                if (Sistema.Executar(Schtasks, "/Create /F /TN \"" + Tarefa + "\" /XML \"" + xml + "\"", App.Log, 30) != 0) throw new Exception("O Agendador do Windows recusou a tarefa. Veja o registro em Ajustes.");
            }
            finally { try { File.Delete(xml); } catch { } }
            Historico.Registrar("agenda", "Limpeza semanal ligada", "Para desligar: página Limpeza, cartão Limpeza automática.");
        }

        static void AtualizarCopia()
        {
            if (string.Equals(Exe, Copia, StringComparison.OrdinalIgnoreCase)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Copia));
            File.Copy(Exe, Copia, true);
        }

        public static void Desligar()
        {
            if (Sistema.Executar(Schtasks, "/Delete /F /TN \"" + Tarefa + "\"", App.Log, 30) != 0) throw new Exception("Não foi possível remover a tarefa do Agendador do Windows.");
            // Só sai o que foi criado aqui; a pasta vai junto se ficar vazia
            try { if (!string.Equals(Exe, Copia, StringComparison.OrdinalIgnoreCase)) { File.Delete(Copia); Directory.Delete(Path.GetDirectoryName(Copia), false); } }
            catch (Exception ex) { App.Log("Cópia do agendamento: " + ex.Message); }
            Historico.Registrar("agenda", "Limpeza semanal desligada", "A tarefa foi removida do Agendador do Windows.");
        }

        // Ao abrir uma versão nova, a cópia usada pela tarefa acompanha
        public static void Conferir()
        {
            try
            {
                if (App.Simular || Exe == null || !File.Exists(Copia)) return;
                if (System.Diagnostics.FileVersionInfo.GetVersionInfo(Copia).FileVersion != App.VersaoNumerica) AtualizarCopia();
            }
            catch (Exception ex) { App.Log("Cópia do agendamento: " + ex.Message); }
        }
    }
}
