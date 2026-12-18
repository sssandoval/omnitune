using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace OmniAdmin
{
    public static partial class App
    {
        static Mutex mutex;
        static EventWaitHandle sinal;

        public static int Hz = 60;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        struct DEVMODE
        {
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int modo, ref DEVMODE dm);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool EnumDisplayDevices(string dev, int i, ref DISPLAY_DEVICE dd, int flags);

        // Maior taxa de atualização entre os monitores ligados (60, 144, 165...)
        static int TaxaDoMonitor()
        {
            int maior = 0;
            for (int i = 0; i < 16; i++)
            {
                var dd = new DISPLAY_DEVICE(); dd.cb = System.Runtime.InteropServices.Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & 1) == 0) continue;   // não está na área de trabalho
                var dm = new DEVMODE(); dm.dmSize = (short)System.Runtime.InteropServices.Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(dd.DeviceName, -1, ref dm) && dm.dmDisplayFrequency > 1) maior = Math.Max(maior, dm.dmDisplayFrequency);
            }
            return maior < 30 ? 60 : Math.Min(maior, 360);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            // Uma instância só: se já estiver aberto, avisa a outra para mostrar a janela
            bool primeiro;
            mutex = new Mutex(true, "OmniAdmin.Nativo.Instancia", out primeiro);
            sinal = new EventWaitHandle(false, EventResetMode.AutoReset, "OmniAdmin.Nativo.Mostrar");
            if (!primeiro) { sinal.Set(); return 0; }

            // Animações na taxa do monitor (o WPF limita a 60 quadros por padrão; em 144/165 Hz fica "travado")
            try
            {
                Hz = TaxaDoMonitor();
                Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata { DefaultValue = Hz });
            }
            catch { }
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("Erro fatal: " + e.ExceptionObject);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true;
                var ex = e.Exception;
                while (ex.InnerException != null && (ex is System.Reflection.TargetInvocationException || ex is System.Windows.Markup.XamlParseException)) ex = ex.InnerException;
                Log(e.Exception.ToString());
                MessageBox.Show("Algo deu errado, mas o OmniAdmin continua aberto.\n\n" + ex.Message + "\n\nDetalhes em: " + ArquivoErro, "OmniAdmin", MessageBoxButton.OK, MessageBoxImage.Warning);
            };

            try
            {
                Config.Carregar();
                Tema.Carregar();
                app.Resources.MergedDictionaries.Add(Ui.Carregar<ResourceDictionary>("Estilos.xaml"));
                Tema.Aplicar();
                Janelas.Criar();
                Janelas.Ilha = new Ilha();
                if (args != null && args.Contains("--windows")) Log("Aberto junto com o Windows");
                try { Inicializacao.Conferir(); } catch { }
                try { Tema.IniciarAuto(); } catch (Exception exa) { App.Log("Tema auto: " + exa.Message); }
                try { if (Config.Atual.VozAtiva) Voz.Ligar(); } catch (Exception exv) { App.Log("Voz: " + exv.Message); }
                try { ServicoGlpi.Iniciar(); } catch (Exception exg) { App.Log("GLPI: " + exg.Message); }
                Tema.Aplicar();
                // Começa só na ilha. Sem a ilha (desligada na Personalização), abre a janela.
                if (!Tema.Atual.Ilha) Janelas.MostrarPrincipal(null, true);
                else if (!Config.Atual.BoasVindas)
                {
                    Config.Atual.BoasVindas = true; Config.Salvar();
                    Janelas.Ilha.Avisar("OmniAdmin aqui! Passe o mouse para abrir", 8);
                }
                else Janelas.Ilha.Avisar("OmniAdmin pronto", 3);

                // Outra instância pediu para mostrar a janela
                var t = new Thread(() =>
                {
                    while (true)
                    {
                        sinal.WaitOne();
                        app.Dispatcher.BeginInvoke(new Action(() => { if (Tema.Atual.Ilha && Janelas.Ilha != null) Janelas.Ilha.Abrir(); else Janelas.MostrarPrincipal(null, true); }));
                    }
                });
                t.IsBackground = true;
                t.Start();

                app.Run();
            }
            catch (Exception ex)
            {
                Log("Falha ao iniciar: " + ex);
                var msg = ex.Message;
                if (ex.InnerException != null) msg += "\n\n" + ex.InnerException.Message;
                MessageBox.Show("O OmniAdmin não conseguiu abrir.\n\n" + msg + "\n\nDetalhes em: " + ArquivoErro, "OmniAdmin", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            GC.KeepAlive(mutex);
            return 0;
        }
    }
}
