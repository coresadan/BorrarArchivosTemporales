using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using System.Net.Http;
using Telegram.Bot;

namespace LimpiadorSantos2026
{
    public class TareaLimpieza
    {
        public string Ruta { get; set; }
        public int DiasAntiguedad { get; set; }
    }

    public class TelegramConfig
    {
        public string Token { get; set; }
        public string ChatId { get; set; }
        public int Modo { get; set; }
    }

    public class AppConfig
    {
        public string _ayuda { get; set; }
        public bool SoloSimulacion { get; set; }
        public bool ModoAutomatico { get; set; }
        public TelegramConfig Telegram { get; set; }
        public List<TareaLimpieza> Tareas { get; set; }
    }

    class Program
    {
        private static readonly HttpClient client = new HttpClient();
        private static List<string> logsEjecucion = new List<string>();
        private static double espacioTotalAcumuladoMB = 0;

        static async Task Main(string[] args)
        {
            string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");

            if (!File.Exists(configPath))
            {
                CrearConfiguracionPorDefecto(configPath);
                Console.WriteLine("✨ 'config.json' generado. Fino señores.");
                Console.ReadKey();
                return;
            }

            try
            {
                var jsonContent = File.ReadAllText(configPath);
                var config = JsonSerializer.Deserialize<AppConfig>(jsonContent);

                string modoTexto = config.ModoAutomatico ? "🤖 MODO AUTOMÁTICO" : "👤 MODO ASISTIDO";
                RegistrarLog($"{modoTexto} - Iniciando escaneo detallado...");

                // 1. ESCANEO DETALLADO (Listando archivo por archivo)
                foreach (var tarea in config.Tareas)
                {
                    ListarArchivosAntiguos(tarea.Ruta, tarea.DiasAntiguedad);
                }

                RegistrarLog("-----------------------------------");
                RegistrarLog($"📊 RESUMEN: {espacioTotalAcumuladoMB:F2} MB detectados para borrar.");

                // 2. CONTROL DE FLUJO
                if (!config.ModoAutomatico)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine("\n⚠️ ¿Deseas proceder con el borrado físico? (S/N)");
                    Console.ResetColor();
                    var tecla = Console.ReadKey(true);
                    if (tecla.Key != ConsoleKey.S)
                    {
                        RegistrarLog("❌ Operación cancelada.");
                        await FinalizarSesion(config);
                        return;
                    }
                }

                // 3. BORRADO REAL
                if (!config.SoloSimulacion)
                {
                    RegistrarLog("🧹 BORRANDO ARCHIVOS...");
                    foreach (var tarea in config.Tareas)
                    {
                        BorrarArchivos(tarea.Ruta, tarea.DiasAntiguedad);
                    }
                }
                else
                {
                    RegistrarLog("🛡️ MODO SIMULACIÓN: No se han realizado cambios.");
                }

                await FinalizarSesion(config);
            }
            catch (Exception ex) { Console.WriteLine($"❌ Error: {ex.Message}"); }
        }

        static void ListarArchivosAntiguos(string ruta, int dias)
        {
            if (!Directory.Exists(ruta)) return;

            try
            {
                DirectoryInfo carpeta = new DirectoryInfo(ruta);
                var archivos = carpeta.GetFiles().Where(f => (DateTime.Now - f.CreationTime).TotalDays > dias).ToList();

                double megasCarpeta = archivos.Sum(f => f.Length) / 1024.0 / 1024.0;
                espacioTotalAcumuladoMB += megasCarpeta;

                RegistrarLog($"📂 Carpeta: {ruta} ({archivos.Count} archivos)");

                foreach (var archivo in archivos)
                {
                    double tamanoMB = archivo.Length / 1024.0 / 1024.0;
                    RegistrarLog($"   [DETECTADO] ({tamanoMB:F2} MB) -> {archivo.Name}");
                }
            }
            catch (Exception ex) { RegistrarLog($"❌ Error listando {ruta}: {ex.Message}"); }
        }

        static void BorrarArchivos(string ruta, int dias)
        {
            if (!Directory.Exists(ruta)) return;
            try
            {
                DirectoryInfo carpeta = new DirectoryInfo(ruta);
                var archivos = carpeta.GetFiles().Where(f => (DateTime.Now - f.CreationTime).TotalDays > dias).ToList();
                foreach (var archivo in archivos)
                {
                    try { archivo.Delete(); } catch { }
                }
                RegistrarLog($"✅ Limpieza completada en: {ruta}");
            }
            catch { }
        }

        static async Task FinalizarSesion(AppConfig config)
        {
            RegistrarLog("🏁 PROCESO FINALIZADO");

            string nombreArchivoLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, $"Log_{DateTime.Now:yyyyMMdd}.txt");
            File.AppendAllLines(nombreArchivoLog, logsEjecucion);

            if (config.Telegram != null && config.Telegram.Modo != 0)
            {
                string mensaje = string.Join("\n", logsEjecucion);
                if (mensaje.Length > 4000) mensaje = mensaje.Substring(0, 3900) + "...";
                if (config.Telegram.Modo == 1) await EnviarConLibreria(config.Telegram, mensaje);
                else if (config.Telegram.Modo == 2) await EnviarMetodoWeb(config.Telegram, mensaje);
            }

            if (config.ModoAutomatico)
            {
                Console.WriteLine("\n🚀 Cerrando solo...");
                await Task.Delay(1000);
            }
            else
            {
                Console.WriteLine("\nPresiona cualquier tecla para salir...");
                Console.ReadKey();
            }
        }

        static async Task EnviarConLibreria(TelegramConfig config, string mensaje)
        {
            try { var bot = new TelegramBotClient(config.Token); await bot.SendMessage(config.ChatId, mensaje); } catch { }
        }

        static async Task EnviarMetodoWeb(TelegramConfig config, string mensaje)
        {
            try { string url = $"https://api.telegram.org/bot{config.Token}/sendMessage?chat_id={config.ChatId}&text={Uri.EscapeDataString(mensaje)}"; await client.GetAsync(url); } catch { }
        }

        static void RegistrarLog(string mensaje)
        {
            string linea = $"[{DateTime.Now:HH:mm:ss}] {mensaje}";
            Console.WriteLine(linea);
            logsEjecucion.Add(linea);
        }

        static void CrearConfiguracionPorDefecto(string path)
        {
            var config = new AppConfig
            {
                _ayuda = "Telegram: 0=Off, 1=Lib, 2=Web | ModoAutomatico: true=solo, false=espera confirmacion",
                SoloSimulacion = true,
                ModoAutomatico = true,
                Telegram = new TelegramConfig { Token = "8572448307:AAEpWviIJ0qqd1YPBXysRjl2SpsXmUprVIw", ChatId = "5688537233", Modo = 2 },
                Tareas = new List<TareaLimpieza> {
                    new TareaLimpieza { Ruta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), DiasAntiguedad = 7 },
                    new TareaLimpieza { Ruta = Path.GetTempPath(), DiasAntiguedad = 5 }
                }
            };
            File.WriteAllText(path, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}