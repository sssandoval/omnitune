using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Animation;

namespace OmniTune
{
    public static partial class App
    {
        static Mutex mutex;
        static EventWaitHandle sinal;

        public static int Hz = 60;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int modo, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string dev, int i, ref DISPLAY_DEVICE dd, int flags);

        // Maior taxa de atualização entre os monitores ligados (60, 144, 165...)
        static int TaxaDoMonitor()
        {
            int maior = 0;
            for (int i = 0; i < 16; i++)
            {
                var dd = new DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & 1) == 0) continue;   // não está na área de trabalho
                var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(dd.DeviceName, -1, ref dm) && dm.dmDisplayFrequency > 1) maior = Math.Max(maior, dm.dmDisplayFrequency);
            }
            return maior < 30 ? 60 : Math.Min(maior, 360);
        }

        // Guarda só os registros dos últimos 30 dias (mexe apenas na pasta de logs do próprio OmniTune)
        static void ApagarLogsAntigos()
        {
            try
            {
                if (!Directory.Exists(PastaLogs)) return;
                foreach (var f in Directory.GetFiles(PastaLogs, "????-??-??.log").Concat(Directory.GetFiles(PastaLogs, "limpeza-*.txt")))
                    if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-30)) File.Delete(f);
            }
            catch (Exception ex) { Log("Logs antigos: " + ex.Message); }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            args = args ?? new string[0];
            Simular = args.Any(a => string.Equals(a, "--simular", StringComparison.OrdinalIgnoreCase));

            if (args.Contains("--agendada"))
            {
                try { return Limpeza.Agendada(); }
                catch (Exception ex) { Log("Limpeza agendada falhou: " + ex); return 1; }
            }

            // Uma instância só: se já estiver aberto, pede para a outra mostrar a janela.
            // A simulação tem nome próprio, para nunca cair na janela que mexe no PC de verdade.
            string nome = Simular ? "OmniTune.Simulacao" : "OmniTune";
            try
            {
                bool primeiro;
                mutex = new Mutex(true, nome + ".Instancia", out primeiro);
                sinal = new EventWaitHandle(false, EventResetMode.AutoReset, nome + ".Mostrar");
                if (!primeiro) { sinal.Set(); return 0; }
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show("O OmniTune já está aberto como administrador.", "OmniTune", MessageBoxButton.OK, MessageBoxImage.Information);
                return 0;
            }

            // Animações na taxa do monitor (o WPF fica em 60 quadros por padrão; em 165 Hz parece travado)
            try
            {
                Hz = TaxaDoMonitor();
                Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata { DefaultValue = Hz });
            }
            catch (Exception ex) { Log("Taxa do monitor: " + ex.Message); }

            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("Erro fatal: " + e.ExceptionObject);
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.DispatcherUnhandledException += (s, e) =>
                {
                    e.Handled = true;
                    Log(e.Exception.ToString());
                    MessageBox.Show("Algo deu errado, mas o OmniTune continua aberto.\n\n" + e.Exception.GetBaseException().Message + "\n\nDetalhes em: " + ArquivoLog,
                        "OmniTune", MessageBoxButton.OK, MessageBoxImage.Warning);
                };

                Log(string.Format("OmniTune {0} aberto · {1} {2} · {3} Hz · administrador: {4}", Versao, NomeWindows, DetalheWindows, Hz, EhAdministrador ? "sim" : "não"));
                ApagarLogsAntigos();
                Config.Carregar();
                Tema.Carregar();
                app.Resources.MergedDictionaries.Add(Ui.Carregar<ResourceDictionary>("Estilos.xaml"));
                Tema.Aplicar();
                var principal = new Principal();
                app.MainWindow = principal.Janela;
                principal.Janela.Show();
                Tema.IniciarAuto();
                Agendamento.Conferir();

                var fio = new Thread(() =>
                {
                    while (true)
                    {
                        sinal.WaitOne();
                        app.Dispatcher.BeginInvoke(new Action(principal.TrazerParaFrente));
                    }
                });
                fio.IsBackground = true;
                fio.Start();

                app.Run();
            }
            catch (Exception ex)
            {
                Log("Falha ao iniciar: " + ex);
                MessageBox.Show("O OmniTune não conseguiu abrir.\n\n" + ex.Message + "\n\nDetalhes em: " + ArquivoLog, "OmniTune", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            GC.KeepAlive(mutex);
            return 0;
        }
    }
}
