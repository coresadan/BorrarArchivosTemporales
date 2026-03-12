using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using System.Net.Http;
using System.Security.Principal;
using System.Diagnostics;
using Telegram.Bot;

namespace LimpiadorSantos2026
{
    // --- CLASES DE CONFIGURACIÓN ---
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
        public string _ayudaModos { get; set; }
        public bool SoloSimulacion { get; set; }
        public TelegramConfig Telegram { get; set; }
        public List<TareaLimpieza> Tareas { get; set; }
    }

    // --- LÓGICA PRINCIPAL ---
    class Program
    {
        private static readonly HttpClient client = new HttpClient();
        private static List<string> logsEjecucion = new List<string>();
        // Acumulador global para el resumen final
        private static double espacioTotalAcumuladoMB = 0;

        static async Task Main(string[] args)
        {
            // Auto-elevación a Administrador
            if (!EsAdministrador())
            {
                EjecutarComoAdministrador();
                return;
            }

            string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");

            if (!File.Exists(configPath))
            {
                CrearConfiguracionPorDefecto(configPath);
                Console.WriteLine("✨ Se ha generado 'config.json' automáticamente.");
                Console.WriteLine("Revísalo y pulsa cualquier tecla para continuar...");
                Console.ReadKey();
            }

            try
            {
                // 1. Cargar configuración
                var jsonContent = File.ReadAllText(configPath);
                var config = JsonSerializer.Deserialize<AppConfig>(jsonContent);

                if (config.SoloSimulacion)
                {
                    RegistrarLog("🛡️ MODO SIMULACIÓN ACTIVADO: No se realizará ningún borrado real.");
                }

                RegistrarLog("🚀 INICIANDO LIMPIEZA AUTOMÁTICA");

                // 2. Procesar cada carpeta configurada
                foreach (var tarea in config.Tareas)
                {
                    EjecutarLimpieza(tarea.Ruta, tarea.DiasAntiguedad, config.SoloSimulacion);
                }

                // Resumen Total de Espacio
                RegistrarLog("-----------------------------------");
                RegistrarLog($"📊 RESUMEN FINAL: Se han procesado {espacioTotalAcumuladoMB:F2} MB en total.");
                RegistrarLog("✅ PROCESO FINALIZADO");

                // 3. Guardar Log físico
                string nombreArchivoLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, $"Log_Limpieza_{DateTime.Now:yyyyMMdd}.txt");
                File.AppendAllLines(nombreArchivoLog, logsEjecucion);

                // 4. Notificar a Telegram según el Modo elegido
                if (config.Telegram != null)
                {
                    string resumenFinal = string.Join("\n", logsEjecucion);
                    if (resumenFinal.Length > 4000)
                        resumenFinal = resumenFinal.Substring(0, 3900) + "\n... (Log recortado por longitud)";

                    switch (config.Telegram.Modo)
                    {
                        case 0:
                            Console.WriteLine("ℹ️ Modo 0: Notificaciones desactivadas.");
                            break;
                        case 1:
                            await EnviarConLibreria(config.Telegram, resumenFinal);
                            break;
                        case 2:
                            await EnviarMetodoWeb(config.Telegram, resumenFinal);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error crítico: {ex.Message}");
            }

            Console.WriteLine("\nPresiona cualquier tecla para salir...");
            Console.ReadKey();
        }

        // --- MODO 1: LIBRERÍA OFICIAL (TELEGRAM.BOT) ---
        static async Task EnviarConLibreria(TelegramConfig config, string mensaje)
        {
            try
            {
                var botClient = new TelegramBotClient(config.Token);
                await botClient.SendMessage(config.ChatId, mensaje);
                Console.WriteLine("📲 [Modo 1] Notificación enviada mediante Librería Oficial.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error en Modo 1 (Librería): {ex.Message}");
            }
        }

        // --- MODO 2: MÉTODO WEB DIRECTO (HTTPCLIENT) ---
        static async Task EnviarMetodoWeb(TelegramConfig config, string mensaje)
        {
            try
            {
                string textoCodificado = Uri.EscapeDataString(mensaje);
                string url = $"https://api.telegram.org/bot{config.Token}/sendMessage?chat_id={config.ChatId}&text={textoCodificado}";
                var response = await client.GetAsync(url);

                if (response.IsSuccessStatusCode)
                    Console.WriteLine("📲 [Modo 2] Notificación enviada mediante Petición Web.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error en Modo 2 (Web): {ex.Message}");
            }
        }

        static void EjecutarLimpieza(string ruta, int dias, bool soloSimulacion)
        {
            // Lista Negra de Seguridad
            string[] listaNegra = {
                @"C:\Windows",
                @"C:\Windows\System32",
                @"C:\Users",
                Path.GetPathRoot(Environment.SystemDirectory)
            };

            if (listaNegra.Any(critica => ruta.TrimEnd('\\').Equals(critica.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
            {
                RegistrarLog($"🚫 BLOQUEADO POR SEGURIDAD: La ruta '{ruta}' es crítica para el sistema.");
                return;
            }

            if (!Directory.Exists(ruta))
            {
                RegistrarLog($"⚠️ Carpeta no encontrada: {ruta}");
                return;
            }

            DirectoryInfo carpeta = new DirectoryInfo(ruta);
            var archivosAntiguos = carpeta.GetFiles()
                .Where(f => (DateTime.Now - f.CreationTime).TotalDays > dias)
                .ToList();

            long bytesCarpeta = archivosAntiguos.Sum(f => f.Length);
            double megasCarpeta = bytesCarpeta / 1024.0 / 1024.0;
            espacioTotalAcumuladoMB += megasCarpeta;

            RegistrarLog($"📂 Carpeta: {ruta} ({archivosAntiguos.Count} archivos | {megasCarpeta:F2} MB detectados)");

            foreach (var archivo in archivosAntiguos)
            {
                try
                {
                    double tamanoMB = archivo.Length / 1024.0 / 1024.0;
                    if (soloSimulacion)
                    {
                        RegistrarLog($"   [SIMULADO] ({tamanoMB:F2} MB) -> {archivo.Name}");
                    }
                    else
                    {
                        archivo.Delete();
                        RegistrarLog($"   🗑️ Borrado ({tamanoMB:F2} MB): {archivo.Name}");
                    }
                }
                catch (Exception ex)
                {
                    RegistrarLog($"   ❌ Error en {archivo.Name}: {ex.Message}");
                }
            }
        }

        // --- MÉTODOS DE ELEVACIÓN DE PRIVILEGIOS ---
        static bool EsAdministrador()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        static void EjecutarComoAdministrador()
        {
            ProcessStartInfo info = new ProcessStartInfo
            {
                FileName = Process.GetCurrentProcess().MainModule.FileName,
                UseShellExecute = true,
                Verb = "runas" // Dispara el aviso de UAC de Windows
            };
            try
            {
                Process.Start(info);
            }
            catch (Exception)
            {
                Console.WriteLine("❌ Se requieren permisos de administrador para continuar.");
            }
        }

        static void CrearConfiguracionPorDefecto(string path)
        {
            var config = new AppConfig
            {
                _ayudaModos = "0: Off | 1: Lib | 2: Web",
                SoloSimulacion = true,
                Telegram = new TelegramConfig
                {
                    Token = "8572448307:AAEpWviIJ0qqd1YPBXysRjl2SpsXmUprVIw",
                    ChatId = "5688537233",
                    Modo = 2
                },
                Tareas = new List<TareaLimpieza>
                {
                    new TareaLimpieza { Ruta = @"C:\Windows\Temp", DiasAntiguedad = 7 },
                    new TareaLimpieza {
                        Ruta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
                        DiasAntiguedad = 5
                    }
                }
            };

            var opciones = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(path, JsonSerializer.Serialize(config, opciones));
        }

        static void RegistrarLog(string mensaje)
        {
            string linea = $"[{DateTime.Now:HH:mm:ss}] {mensaje}";
            Console.WriteLine(linea);
            logsEjecucion.Add(linea);
        }
    }
}