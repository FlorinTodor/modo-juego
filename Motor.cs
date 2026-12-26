using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ModoJuego
{
    static class Datos
    {
        public static readonly string Carpeta = Environment.GetEnvironmentVariable("MODOJUEGO_DATOS") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModoJuego");
        public static string Registros { get { return Path.Combine(Carpeta, "logs"); } }
    }

    static class Registro
    {
        static readonly object cerrojo = new object();
        static void Escribir(string nivel, string texto)
        {
            lock (cerrojo)
            {
                try
                {
                    Directory.CreateDirectory(Datos.Registros);
                    File.AppendAllText(Path.Combine(Datos.Registros, DateTime.Now.ToString("yyyy-MM-dd") + ".log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + nivel + " " + texto + Environment.NewLine, new UTF8Encoding(false));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        public static void Info(string t) { Escribir("INFO ", t); }
        public static void Aviso(string t) { Escribir("AVISO", t); }
        public static void Error(string t, Exception e) { Escribir("ERROR", t + (e == null ? "" : ": " + e)); }
        public static void BorrarAntiguos()
        {
            try
            {
                if (!Directory.Exists(Datos.Registros)) return;
                foreach (string f in Directory.GetFiles(Datos.Registros, "????-??-??.log"))
                    if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-30)) File.Delete(f);
            }
            catch (Exception e) { Error("No se han podido borrar registros antiguos", e); }
        }
    }

    // Ajustes en texto plano: clave=valor
    class Ajustes
    {
        readonly Dictionary<string, string> v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static string Archivo { get { return Path.Combine(Datos.Carpeta, "ajustes.txt"); } }
        public Ajustes()
        {
            try
            {
                if (File.Exists(Archivo))
                    foreach (string l in File.ReadAllLines(Archivo)) { int i = l.IndexOf('='); if (i > 0) v[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); }
            }
            catch (Exception e) { Registro.Error("No se han podido leer los ajustes", e); }
        }
        public bool Leer(string clave, bool defecto) { string s; lock (v) return v.TryGetValue(clave, out s) ? s == "1" : defecto; }
        public void Poner(string clave, bool valor)
        {
            try
            {
                lock (v)
                {
                    v[clave] = valor ? "1" : "0";
                    Directory.CreateDirectory(Datos.Carpeta);
                    string tmp = Archivo + ".tmp";
                    File.WriteAllLines(tmp, v.OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value).ToArray());
                    if (File.Exists(Archivo)) File.Replace(tmp, Archivo, null); else File.Move(tmp, Archivo);
                }
            }
            catch (Exception e) { Registro.Error("No se han podido guardar los ajustes", e); }
        }
    }

    class App
    {
        public string Clave, Nombre;
        public bool Conocida, EnUso, Trabajando;
        public long Ram;
        public List<Process> Procesos = new List<Process>();
        public string Estado { get { return EnUso ? "En uso" : Trabajando ? "Trabajando (¿descarga?)" : "En segundo plano"; } }
    }

    class Resultado { public List<string> Cerradas = new List<string>(), Fallos = new List<string>(), Saltadas = new List<string>(); public long Ram, Liberada; }

    static class Motor
    {
        // Programas que vienen marcados para cerrar: nombre visible, procesos.
        static readonly string[][] conocidas = {
            new[]{"WhatsApp","WhatsApp","WhatsApp.Root"}, new[]{"Enlace Móvil","PhoneExperienceHost"},
            new[]{"Spotify de la barra de juegos","SpotifyXboxGamebarWebView"}, new[]{"App de Xbox","XboxPcApp","XboxPcAppFT"},
            new[]{"Chrome","chrome"}, new[]{"Brave","brave"}, new[]{"Edge","msedge"}, new[]{"Teams","ms-teams","Teams"},
            new[]{"Telegram","Telegram"}, new[]{"Steam","steam","steamwebhelper"}, new[]{"Epic Games","EpicGamesLauncher","EpicWebHelper"},
            new[]{"EA","EADesktop","EALauncher"}, new[]{"Ubisoft Connect","upc","UbisoftConnect","UplayWebCore"},
            new[]{"CurseForge / Overwolf","CurseForge","Overwolf","OverwolfBrowser","OverwolfHelper","OverwolfHelper64"}, new[]{"uTorrent","utweb","uTorrent"} };
        // Nunca se tocan ni se muestran: sistema, drivers, seguridad, terminales, juego, voz, musica y copias en la nube.
        static readonly Regex protegidos = new Regex(@"^(ModoJuego.*|claude.*|node|pwsh|powershell|cmd|conhost|OpenConsole|WindowsTerminal|wt|bash|sh|mintty|git.*|gh|ssh.*|cargo|rustc|dotnet|" +
            @"python.*|py|java|javaw|mspdbsrv|vctip|cl|link|MSBuild|VBCSCompiler|" +   // herramientas de programar: pueden estar trabajando sin ventana
            @"AmericasLauncher|vodka.*|victory.*|larp.*|darner|foxhound.*|kerosene.*|virage|game_scarlett.*|Discord.*|Spotify|SpotifyLauncher|crashpad_handler|OneDrive.*|FileCoAuth|MEGA.*|" +
            @"EarTrumpet|TranslucentTB|nv.*|NVIDIA.*|RTX.*|Corsair.*|iCUE.*|lghub.*|Razer.*|Rtk.*|Aac.*|Armoury.*|Asus.*|SecurityHealth.*|MsMpEng|CrossDevice.*|GameBar.*|EdgeGameAssist|" +
            @"gamingservices.*|XboxService|XboxGameBar.*|GameInput.*|Widget.*|MicrosoftStartFeedProvider|explorer|Windscribe.*|OpenVPN.*|WireGuard.*|KeePass.*|Bitwarden.*|1Password.*)$", RegexOptions.IgnoreCase);
        static readonly Regex rutasProtegidas = new Regex(@"\\WindowsApps\\(MicrosoftWindows\.|Microsoft\.(WindowsAppRuntime|SecHealthUI|PowerShell|WindowsTerminal|WinAppRuntime))|\\Windows Defender\\|\\Common Files\\microsoft shared\\|\\NVIDIA|\\Corsair\\", RegexOptions.IgnoreCase);
        static readonly Regex juegos = new Regex(@"^(vodka(-6gb|-6gb-dev|-continued|-rdna)?|victory|larp|darner|foxhound|kerosene)$", RegexOptions.IgnoreCase);
        static readonly string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        static readonly int sesion = Process.GetCurrentProcess().SessionId;
        static readonly object unaVez = new object();
        public static string[] Solo;   // pruebas: limita la lista a estos procesos

        public static bool JuegoAbierto()
        {
            bool si = false;
            foreach (Process p in Process.GetProcesses()) { try { if (juegos.IsMatch(p.ProcessName)) si = true; } catch (InvalidOperationException) { } p.Dispose(); }
            return si;
        }

        public static List<App> Escanear(int medirMs)
        {
            var padres = Nativo.Padres();
            var visibles = Nativo.ProcesosConVentana();
            var apps = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
            var dueño = new Dictionary<int, App>();
            var web = new List<Process>();
            foreach (Process p in Process.GetProcesses())
            {
                string n; int id;
                try { id = p.Id; n = p.ProcessName; if (p.SessionId != sesion) { p.Dispose(); continue; } }
                catch (Exception) { p.Dispose(); continue; }   // ya se ha cerrado
                if (Solo != null && !Solo.Contains(n, StringComparer.OrdinalIgnoreCase)) { p.Dispose(); continue; }
                if (n.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase)) { web.Add(p); continue; }
                string[] c = conocidas.FirstOrDefault(x => x.Skip(1).Contains(n, StringComparer.OrdinalIgnoreCase));
                string ruta = Nativo.Ruta(id);
                if (c == null && Solo == null && (ruta == null || protegidos.IsMatch(n) || ruta.StartsWith(windows, StringComparison.OrdinalIgnoreCase) || rutasProtegidas.IsMatch(ruta))) { p.Dispose(); continue; }
                string clave = c != null ? c[1] : n;
                App a;
                if (!apps.TryGetValue(clave, out a)) { a = new App { Clave = clave, Conocida = c != null || Solo != null, Nombre = c != null ? c[0] : Descripcion(ruta, n) }; apps[clave] = a; }
                a.Procesos.Add(p); dueño[id] = a;
            }
            // Las ventanas web internas cuentan para el programa que las ha abierto.
            foreach (Process p in web)
            {
                int id = p.Id, vueltas = 0; App a = null;
                while (vueltas++ < 10 && padres.TryGetValue(id, out id)) if (dueño.TryGetValue(id, out a)) break;
                if (a != null) a.Procesos.Add(p); else p.Dispose();
            }
            var antes = new Dictionary<int, ulong>();
            foreach (App a in apps.Values) foreach (Process p in a.Procesos) antes[p.Id] = Nativo.Escrito(p.Id);
            if (medirMs > 0) { Thread.Sleep(medirMs); visibles.UnionWith(Nativo.ProcesosConVentana()); }
            foreach (App a in apps.Values)
            {
                ulong escrito = 0;
                foreach (Process p in a.Procesos)
                {
                    try { a.Ram += p.WorkingSet64; } catch (InvalidOperationException) { }
                    if (visibles.Contains(p.Id)) a.EnUso = true;
                    ulong d = Nativo.Escrito(p.Id); if (d > antes[p.Id]) escrito += d - antes[p.Id];
                }
                a.Trabajando = medirMs > 0 && escrito * 1000 / (ulong)medirMs > 300 * 1024;   // mas de 300 KB/s escritos
            }
            return apps.Values.Where(a => a.Conocida || a.Ram > 20L << 20).OrderByDescending(a => a.Conocida).ThenByDescending(a => a.Ram).ToList();
        }

        static string Descripcion(string ruta, string n)
        {
            try { string d = (FileVersionInfo.GetVersionInfo(ruta).FileDescription ?? "").Trim(); return d.Length > 1 ? d : n; }
            catch (Exception) { return n; }
        }

        public static void Soltar(IEnumerable<App> apps) { if (apps != null) foreach (App a in apps) foreach (Process p in a.Procesos) p.Dispose(); }
        public static bool Marcada(Ajustes aj, App a) { return aj.Leer("cerrar:" + a.Clave, a.Conocida); }

        public static Resultado Limpiar(string motivo, Ajustes aj, bool simular, Func<App, bool> filtro)
        {
            lock (unaVez)
            {
                var r = new Resultado(); long libreAntes = Nativo.RamLibre();
                Registro.Info("Limpieza (" + motivo + (simular ? ", simulada" : "") + "). RAM usada: " + Mb(Nativo.RamTotal() - libreAntes) + " MB");
                List<App> apps = Escanear(1500);
                foreach (App a in apps)
                {
                    if (!Marcada(aj, a)) { Registro.Info("  No marcada: " + a.Nombre + " (" + Mb(a.Ram) + " MB, " + a.Estado + ")"); continue; }
                    if (a.EnUso || a.Trabajando) { r.Saltadas.Add(a.Nombre); Registro.Info("  Se deja: " + a.Nombre + " (" + a.Estado + ")"); continue; }
                    if (filtro != null && !filtro(a)) continue;
                    if (simular) { r.Cerradas.Add(a.Nombre); r.Ram += a.Ram; Registro.Info("  Cerraría: " + a.Nombre + " (" + Mb(a.Ram) + " MB)"); continue; }
                    string fallo = null;
                    foreach (Process p in a.Procesos)
                    {
                        try { if (!p.HasExited) p.Kill(); }
                        catch (InvalidOperationException) { }   // ya cerrado
                        catch (Exception e) { bool vivo = true; try { vivo = !p.WaitForExit(500); } catch (Exception) { } if (vivo) fallo = p.Id + " " + e.Message; }
                    }
                    foreach (Process p in a.Procesos) { try { if (!p.WaitForExit(6000)) fallo = fallo ?? p.Id + " sigue abierto"; } catch (Exception) { } }
                    if (fallo != null) { r.Fallos.Add(a.Nombre); Registro.Aviso("No se ha podido cerrar del todo " + a.Nombre + ": " + fallo); }
                    else { r.Cerradas.Add(a.Nombre); r.Ram += a.Ram; Registro.Info("  Cerrado: " + a.Nombre + " (" + a.Procesos.Count + " procesos, " + Mb(a.Ram) + " MB)"); }
                }
                Soltar(apps);
                if (!simular && r.Cerradas.Count > 0)
                {
                    Thread.Sleep(2500);
                    // Lo liberado de verdad: los programas comparten memoria y la suma de cada uno sale mas alta.
                    r.Liberada = Math.Max(0, Nativo.RamLibre() - libreAntes);
                    List<App> luego = Escanear(0);
                    foreach (App a in luego) if (r.Cerradas.Contains(a.Nombre)) Registro.Aviso(a.Nombre + " se ha vuelto a abrir solo");
                    Soltar(luego);
                }
                Registro.Info("Fin: " + r.Cerradas.Count + " cerrados, " + r.Saltadas.Count + " en uso, " + r.Fallos.Count + " fallos, suman " + Mb(r.Ram) + " MB, liberados " + Mb(r.Liberada) + " MB. RAM usada: " + Mb(Nativo.RamTotal() - Nativo.RamLibre()) + " MB");
                return r;
            }
        }
        public static long Mb(long b) { return b >> 20; }
    }

    static class Nativo
    {
        delegate bool Enum(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Enum f, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, Enum f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint acceso, bool hereda, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
        [StructLayout(LayoutKind.Sequential)] struct Io { public ulong a, b, c, Lee, Escribe, Otro; }
        [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, out Io c);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Entrada { public int Tam; public int Uso; public int Pid; public IntPtr Heap; public int Mod; public int Hilos; public int Padre; public int Prio; public int Marcas; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe; }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint f, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref Entrada e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref Entrada e);
        [StructLayout(LayoutKind.Sequential)] struct Mem { public int Tam; public int Carga; public ulong Total, Libre, a, b, c, d, e; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem m);

        static Mem Memoria() { var m = new Mem(); m.Tam = Marshal.SizeOf(typeof(Mem)); GlobalMemoryStatusEx(ref m); return m; }
        public static long RamLibre() { return (long)Memoria().Libre; }
        public static long RamTotal() { return (long)Memoria().Total; }

        // Incluye ventanas minimizadas y de otros escritorios virtuales. Solo descarta las apps de la tienda que Windows ha suspendido.
        public static HashSet<int> ProcesosConVentana()
        {
            var r = new HashSet<int>();
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || GetWindowTextLength(h) == 0) return true;
                var c = new StringBuilder(128); GetClassName(h, c, 128); string clase = c.ToString();
                bool tienda = clase == "ApplicationFrameWindow" || clase == "Windows.UI.Core.CoreWindow";
                int oculta; if (tienda && DwmGetWindowAttribute(h, 14, out oculta, 4) == 0 && oculta != 0) return true;
                int pid; GetWindowThreadProcessId(h, out pid); r.Add(pid);
                if (clase == "ApplicationFrameWindow") EnumChildWindows(h, (x, y) => { int q; GetWindowThreadProcessId(x, out q); r.Add(q); return true; }, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
            return r;
        }
        public static string Ruta(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
            try { var s = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; } finally { CloseHandle(h); }
        }
        public static ulong Escrito(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return 0;
            try { Io c; return GetProcessIoCounters(h, out c) ? c.Escribe : 0; } finally { CloseHandle(h); }
        }
        public static Dictionary<int, int> Padres()
        {
            var r = new Dictionary<int, int>(); IntPtr h = CreateToolhelp32Snapshot(2, 0); if (h == new IntPtr(-1)) return r;
            try { var e = new Entrada(); e.Tam = Marshal.SizeOf(typeof(Entrada)); if (Process32FirstW(h, ref e)) do r[e.Pid] = e.Padre; while (Process32NextW(h, ref e)); }
            finally { CloseHandle(h); }
            return r;
        }
        // Memoria grafica total usada, segun el driver de NVIDIA. -1 si no se puede leer.
        public static int[] Grafica()
        {
            try
            {
                string exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"); if (!File.Exists(exe)) return null;
                using (Process p = Process.Start(new ProcessStartInfo(exe, "--query-gpu=memory.used,memory.total --format=csv,noheader,nounits") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    if (!p.WaitForExit(4000)) { p.Kill(); return null; }
                    string[] v = p.StandardOutput.ReadLine().Split(','); return new[] { int.Parse(v[0].Trim()), int.Parse(v[1].Trim()) };
                }
            }
            catch (Exception e) { Registro.Error("No se ha podido leer la memoria de la gráfica", e); return null; }
        }
    }
}
