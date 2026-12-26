using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Modo juego")]
[assembly: AssemblyProduct("Modo juego")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace ModoJuego
{
    static class Programa
    {
        [STAThread]
        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Registro.Error("Fallo no controlado", e.ExceptionObject as Exception);
            Func<string, string> valor = k => { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; };
            if (valor("--solo") != null) Motor.Solo = valor("--solo").Split(',');
            if (args.Contains("--simular") || args.Contains("--limpiar"))
                return Motor.Limpiar("orden directa", new Ajustes(), args.Contains("--simular"), null).Fallos.Count == 0 ? 0 : 1;
            string captura = valor("--captura");
            bool nuevo;
            using (var unico = new Mutex(true, "ModoJuego.Unico" + (captura == null ? "" : ".Prueba"), out nuevo))
            using (var aviso = new EventWaitHandle(false, EventResetMode.AutoReset, "ModoJuego.Mostrar" + (captura == null ? "" : ".Prueba")))
            {
                if (!nuevo) { aviso.Set(); return 0; }
                Registro.BorrarAntiguos();
                Registro.Info("Modo juego abierto (" + Assembly.GetExecutingAssembly().GetName().Version + ")");
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (s, e) => { Registro.Error("Fallo en la ventana", e.Exception); e.Handled = true; };
                new Principal(app, aviso, captura).Arrancar(args.Contains("--bandeja"));
                app.Run();
                Registro.Info("Modo juego cerrado");
            }
            return 0;
        }
    }

    class Principal
    {
        const string ClaveInicio = @"Software\Microsoft\Windows\CurrentVersion\Run";
        readonly Application app; readonly Window v; readonly Ajustes aj = new Ajustes(); readonly string captura;
        readonly Button limpiar; readonly TextBlock estado, memoria; readonly StackPanel lista; readonly WF.NotifyIcon bandeja;
        readonly Dictionary<string, DateTime> sinUso = new Dictionary<string, DateTime>();
        bool ocupado, salir, avisado, juegoAntes; int ticks;

        T Buscar<T>(string n) where T : class { return v.FindName(n) as T; }
        static Stream Recurso(string n) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(n); }

        public Principal(Application a, EventWaitHandle aviso, string cap)
        {
            app = a; captura = cap;
            using (Stream s = Recurso("Ventana.xaml")) v = (Window)XamlReader.Load(s);
            using (Stream s = Recurso("icono.ico")) v.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            limpiar = Buscar<Button>("Limpiar"); estado = Buscar<TextBlock>("Estado"); memoria = Buscar<TextBlock>("Memoria"); lista = Buscar<StackPanel>("Lista");
            limpiar.Click += (s, e) => Limpiar("botón", null);
            Buscar<Button>("Actualizar").Click += (s, e) => Refrescar(null);
            Buscar<Button>("VerLogs").Click += (s, e) => { Directory.CreateDirectory(Datos.Registros); Process.Start("explorer.exe", "\"" + Datos.Registros + "\""); };
            Buscar<Button>("Launcher").Click += (s, e) => AbrirLauncher();
            Casilla("AlJugar", "auto:juego", true); Casilla("Inactivos", "auto:inactivos", false);
            var inicio = Buscar<CheckBox>("ConWindows");
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ClaveInicio)) inicio.IsChecked = k != null && k.GetValue("ModoJuego") != null;
            inicio.Click += (s, e) => PonerInicio(inicio.IsChecked == true);

            var menu = new WF.ContextMenuStrip();
            menu.Items.Add("Limpiar ahora", null, (s, e) => Limpiar("icono", null));
            menu.Items.Add("Abrir", null, (s, e) => Mostrar());
            menu.Items.Add("Salir", null, (s, e) => Salir());
            using (Stream s = Recurso("icono.ico")) bandeja = new WF.NotifyIcon { Icon = new System.Drawing.Icon(s), Text = "Modo juego", ContextMenuStrip = menu };
            bandeja.DoubleClick += (s, e) => Mostrar();
            v.Closing += (s, e) =>
            {
                if (salir || !(aj.Leer("auto:juego", true) || aj.Leer("auto:inactivos", false))) { if (!salir) Salir(); return; }
                e.Cancel = true; v.Hide(); bandeja.Visible = true;
                if (!avisado) { avisado = true; bandeja.ShowBalloonTip(4000, "Modo juego sigue activo", "Está junto al reloj. Para cerrarlo: clic derecho, Salir.", WF.ToolTipIcon.Info); }
            };
            var hilo = new Thread(() => { while (true) { aviso.WaitOne(); app.Dispatcher.BeginInvoke(new Action(Mostrar)); } }) { IsBackground = true };
            hilo.Start();
        }

        public void Arrancar(bool oculto)
        {
            if (captura != null) { v.WindowStartupLocation = WindowStartupLocation.Manual; v.Left = -5000; v.ShowInTaskbar = false; v.ShowActivated = false; v.Show(); Refrescar(Capturar); return; }
            if (oculto) bandeja.Visible = true; else { v.Show(); Refrescar(null); }
            juegoAntes = Motor.JuegoAbierto();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) }; t.Tick += (s, e) => Vigilar(); t.Start();
        }

        void Casilla(string n, string clave, bool defecto)
        {
            var c = Buscar<CheckBox>(n); c.IsChecked = aj.Leer(clave, defecto);
            c.Click += (s, e) => { aj.Poner(clave, c.IsChecked == true); Registro.Info("Opción «" + c.Content + "»: " + (c.IsChecked == true ? "sí" : "no")); };
        }

        void PonerInicio(bool si)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ClaveInicio))
                if (si) k.SetValue("ModoJuego", "\"" + Assembly.GetExecutingAssembly().Location + "\" --bandeja"); else k.DeleteValue("ModoJuego", false);
            Registro.Info("Abrir al encender el PC: " + (si ? "sí" : "no"));
        }

        void Mostrar() { bandeja.Visible = false; v.Show(); if (v.WindowState == WindowState.Minimized) v.WindowState = WindowState.Normal; v.Activate(); Refrescar(null); }
        void Salir() { salir = true; bandeja.Visible = false; bandeja.Dispose(); app.Shutdown(); }

        void Fondo<T>(Func<T> trabajo, Action<T> fin)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                T r = default(T); Exception fallo = null;
                try { r = trabajo(); } catch (Exception e) { fallo = e; Registro.Error("Fallo en segundo plano", e); }
                app.Dispatcher.BeginInvoke(new Action(() =>
                {
                    ocupado = false; limpiar.IsEnabled = true;
                    if (fallo != null) estado.Text = "Ha fallado algo. Está apuntado en los registros."; else fin(r);
                }));
            });
        }

        void Refrescar(Action luego)
        {
            if (ocupado) return; ocupado = true;
            Fondo(() => Tuple.Create(Motor.Escanear(800), Nativo.Grafica()), r => { Pintar(r.Item1, r.Item2); if (luego != null) luego(); });
        }

        void Pintar(List<App> apps, int[] g)
        {
            memoria.Text = string.Format("RAM {0:0.0} de {1:0} GB", (Nativo.RamTotal() - Nativo.RamLibre()) / 1073741824.0, Nativo.RamTotal() / 1073741824.0) +
                (g == null ? "" : string.Format("\nGráfica {0:0.0} de {1:0} GB", g[0] / 1024.0, g[1] / 1024.0));
            lista.Children.Clear(); int n = 0; long mb = 0;
            foreach (App a in apps)
            {
                string clave = a.Clave; string nombre = a.Nombre;
                if (Motor.Marcada(aj, a) && !a.EnUso && !a.Trabajando) { n++; mb += a.Ram; }
                var d = new DockPanel();
                var info = new TextBlock { Text = a.Estado + "  ·  " + Motor.Mb(a.Ram) + " MB", Foreground = new SolidColorBrush(a.EnUso ? Color.FromRgb(0x9F, 0xE8, 0xBE) : Color.FromRgb(0xA5, 0xAB, 0xB6)), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
                DockPanel.SetDock(info, Dock.Right); d.Children.Add(info);
                d.Children.Add(new TextBlock { Text = nombre, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                var c = new CheckBox { IsChecked = Motor.Marcada(aj, a), Content = d };
                System.Windows.Automation.AutomationProperties.SetName(c, nombre);
                c.Click += (s, e) => { aj.Poner("cerrar:" + clave, c.IsChecked == true); Registro.Info("Cerrar " + nombre + ": " + (c.IsChecked == true ? "sí" : "no")); };
                lista.Children.Add(c);
            }
            if (apps.Count == 0) lista.Children.Add(new TextBlock { Text = "No hay nada que cerrar.", Foreground = Brushes.Gray, Margin = new Thickness(0, 8, 0, 0) });
            if (!estado.Text.StartsWith("Cerrado")) estado.Text = n == 0 ? "Todo limpio: no hay nada que cerrar." : (n == 1 ? "Hay 1 programa" : "Hay " + n + " programas") + " que puedes cerrar (hasta " + Motor.Mb(mb) + " MB).";
            Motor.Soltar(apps);
        }

        void Limpiar(string motivo, Func<App, bool> filtro)
        {
            if (ocupado) return; ocupado = true; limpiar.IsEnabled = false; estado.Text = "Limpiando…";
            Fondo(() => Motor.Limpiar(motivo, aj, false, filtro), r =>
            {
                string t = r.Cerradas.Count == 0 ? "Cerrado: nada, no hacía falta." : "Cerrado: " + string.Join(", ", r.Cerradas) + (r.Liberada >> 20 > 0 ? " (" + Motor.Mb(r.Liberada) + " MB liberados)." : ".");
                if (r.Fallos.Count > 0) t += " No se ha podido cerrar: " + string.Join(", ", r.Fallos) + ".";
                estado.Text = t;
                if (v.IsVisible) Refrescar(null);
            });
        }

        void Vigilar()
        {
            ticks++;
            bool juego = Motor.JuegoAbierto(), abre = juego && !juegoAntes; juegoAntes = juego;
            if (juego && !abre) return;   // con el juego en marcha no se gasta nada
            if (abre) { Registro.Info("Juego detectado"); if (aj.Leer("auto:juego", true)) { Limpiar("al abrir el juego", null); return; } }
            if (!aj.Leer("auto:inactivos", false)) { sinUso.Clear(); return; }
            if (ticks % 6 != 0 || ocupado) return;
            ocupado = true;
            Fondo(() => Motor.Escanear(800), apps =>
            {
                var libres = new HashSet<string>(apps.Where(a => !a.EnUso && !a.Trabajando).Select(a => a.Clave));
                foreach (string k in sinUso.Keys.ToList()) if (!libres.Contains(k)) sinUso.Remove(k);
                foreach (string k in libres) if (!sinUso.ContainsKey(k)) sinUso[k] = DateTime.UtcNow;
                bool hay = apps.Any(a => Motor.Marcada(aj, a) && Vencida(a)); Motor.Soltar(apps);
                if (hay) Limpiar("10 minutos sin usarse", Vencida);
            });
        }
        bool Vencida(App a) { DateTime t; return sinUso.TryGetValue(a.Clave, out t) && DateTime.UtcNow - t >= TimeSpan.FromMinutes(10); }

        void AbrirLauncher()
        {
            string f = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "launcher.txt");
            string exe = File.Exists(f) ? File.ReadAllText(f).Trim() : "";
            if (Process.GetProcessesByName("AmericasLauncher").Length > 0) { estado.Text = "El launcher ya está abierto."; return; }
            if (!File.Exists(exe)) { estado.Text = "No encuentro el launcher. Su ruta se pone en launcher.txt."; Registro.Aviso("No existe el launcher: " + exe); return; }
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe) }); Registro.Info("Launcher abierto");
        }

        void Capturar()
        {
            v.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var c = (FrameworkElement)v.Content; var b = new RenderTargetBitmap((int)(c.ActualWidth + 48), (int)(c.ActualHeight + 40), 96, 96, PixelFormats.Pbgra32);
                var dv = new DrawingVisual(); using (DrawingContext dc = dv.RenderOpen()) { dc.DrawRectangle(v.Background, null, new Rect(0, 0, c.ActualWidth + 48, c.ActualHeight + 40)); dc.DrawRectangle(new VisualBrush(c), null, new Rect(24, 20, c.ActualWidth, c.ActualHeight)); }
                b.Render(dv); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream s = File.Create(captura)) e.Save(s);
                Salir();
            }));
        }
    }
}
