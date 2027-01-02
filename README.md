# Mando

**El centro de mando OLED para tu escritorio, tu pantalla secundaria y tu cuarto.**

Mando reúne **Mando Desktop** (Windows), **Mando Hub** (tu celular fijo conectado por USB) y **Mando Remote** (tu celular personal por Wi-Fi) para controlar hardware, juegos, música, Discord, clima, fútbol, agentes de IA, TV y aire acondicionado desde un solo ecosistema.

![Botonera OLED de Mando Hub](docs/screenshots/phone-deck.png)

---

## Qué incluye

### Botonera OLED y Lanzador de Juegos
Accedé a tus apps, macros, controles del celular y audio en un toque, con vista normal o compacta al contraer el reproductor, y controlá el progreso de tu música directamente desde la barra de reproducción. Reuní todos tus juegos instalados en un solo lugar (Steam, Xbox, Epic, EA y Ubisoft), con detección automática de tus partidas activas e indicador visual claro y apilado cuando tenés varios juegos abiertos.

### Monitoreo de hardware en tiempo real
Seguí **CPU, GPU, VRAM, RAM, red, todos tus discos y FPS** con actualización en vivo instantánea, gráficos fluidos, alertas configurables e historial automático de temperaturas.

![Monitoreo de rendimiento en vivo](docs/screenshots/phone-performance.png)

### Reloj, Clima y Fútbol en vivo
Funciona incluso con la PC apagada: reloj, pronóstico animado, torneos, seguimiento rápido en vivo de partidos con alerta activa y **Vista Estadio** en tiempo real.

![Clima y fútbol en tiempo real](docs/screenshots/phone-weather-futbol.png)

### Control Remoto IR, Voz y Audio
- **TV y Aire Acondicionado** por infrarrojos sin depender de la PC, con confirmación acústica automática del pitido del aire y reintentos cancelables, temporizadores unificados programables por duración o a una hora específica, prueba rápida de señal y modo de calibración de puntería IR para el aire.
- **Bluetooth de la PC:** controlá el adaptador, conectá o desconectá equipos emparejados y buscá dispositivos nuevos para vincularlos desde el celular.
- **Audio y micrófono del celular:** mezclador por aplicación, cambio de salida y opción para usar tu celular como micrófono de la PC, incluso en segundo plano.
- **Comandos de voz** activables por proximidad en el celular Hub, atajo rápido en la PC, gesto en auriculares Bluetooth (abriendo el micrófono solo mientras hablás para mantener el audio HD) o desde el joystick PlayStation (`Share + clic de touchpad`), con transcripción local acelerada por GPU o CPU en instalación compartida reutilizable, descarga automática de memoria gráfica al abrir juegos pesados, respuesta instantánea configurable, pausa y reanudación automática de tu música, respaldo offline en el celular y comandos encadenados en una sola frase para controlar tu equipo, apps, juegos, búsquedas web y dispositivos del hogar.
- **Brillo automático adaptativo** en el celular y sincronizado con tus pantallas de la PC, con ajuste individual por monitor y velocidad de transición configurable.
- **Salud y alertas de batería del celular** accesibles desde cualquier pantalla, con temperatura, estado de carga y avisos térmicos configurables.
- **Indicadores rápidos en la barra superior** para ver de un vistazo el estado de Internet por USB y si el aire acondicionado está encendido.

### Agentes de IA en vivo
Seguí en tiempo real la actividad de tus agentes de Antigravity en una vista superpuesta no invasiva sobre cualquier pantalla, con resumen de contexto, consumo de tokens y alertas de cuota o saturación.

![Monitor de agentes de IA en vivo](docs/screenshots/phone-agents.png)

### Mando Remote (app compañera en tu celular personal)
Controlá todo a distancia desde tu teléfono de uso diario en una interfaz vertical compacta de una sola pantalla, sin desplazamientos, y con tema visual sincronizado con **Mando Hub**. Se descubre automáticamente por Wi-Fi a través del hub —sin exponer tu PC a la red— y te permite manejar música, volumen y salidas de audio, **TV y Aire Acondicionado con temporizadores (incluso con la PC apagada)**, estado rápido del equipo y acciones de energía.

### Mando Desktop (panel de control para Windows)
Administrá la conexión por USB, personalizá la botonera mediante arrastrar y soltar, elegí el tamaño de íconos, cambiá entre temas visuales sincronizados y configurá brillo por pantalla, agentes de IA, alertas, voz, cambio de pantalla con el touchpad del joystick PlayStation o el modo Demo desde una interfaz compacta de una sola pantalla con secciones desplegables, sin desplazamientos.

![Panel de control de Mando Desktop](docs/screenshots/pc-dashboard.png)

---

## Qué necesitás (Requisitos)

**Obligatorios:**
- **PC con Windows 10 u 11.**
- **Celular Android** con la app nativa instalada.
- **Cable USB** para conectar el celular directamente a tu PC con máxima estabilidad.

**Opcionales (para desbloquear extras):**
- **MSI Afterburner + RTSS:** muestra FPS y temperaturas detalladas de CPU.
- **Emisor infrarrojo (IR) en el celular:** necesario para controlar TV y aire acondicionado.
- **Discord:** para usar el control de voz y volumen por participante.
- **JDK 17 + Android SDK:** solo si querés compilar e instalar el APK desde cero.

---

## Instalación paso a paso

1. **Descargá el proyecto** (botón verde *Code → Download ZIP* y descomprimilo, o usá `git clone`):
   ```powershell
   git clone https://github.com/guillebrito/Mando.git
   cd Mando
   ```
2. **Prepará el celular fijo (Mando Hub):**
   - En Android abrí **Ajustes → Acerca del teléfono** y tocá **7 veces** en *Número de compilación*.
   - Entrá a **Opciones de desarrollador**, activá **Depuración USB**, conectalo a la PC y aceptá el permiso en la pantalla.
3. **Compilá e iniciá todo** desde PowerShell dentro de la carpeta `Mando`:
   ```powershell
   # Mando Desktop + Mando Hub instalado y abierto automáticamente
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -Apk -Install -Run

   # Opcional: compilar también la app compañera Mando Remote
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -RemoteApk
   ```

---

## Primer uso (en 2 minutos)

1. **Conectá ambos equipos:** enchufá tu celular hub por cable USB; al iniciar `Mando.exe`, se vincula y se sincroniza automáticamente.
2. **Abrí Mando Desktop:** buscá el ícono de **Mando** en la bandeja del sistema (junto al reloj).
3. **Personalizalo a tu gusto:**
   - **Estado:** elegí tu **tema visual** (se sincroniza al instante con el celular) y el inicio automático con Windows.
   - **Botonera:** arrastrá botones para ordenarlos, sumá tus apps o accesos favoritos y elegí el tamaño de los íconos.
   - **Clima y Fútbol:** configurá tu ciudad y tus equipos favoritos para recibir alertas.
   - **Alertas y Voz:** ajustá y probá al instante los avisos de hardware y batería del celular, configurá los disparadores y la memoria del motor de voz, y encontrá comandos fácilmente desde la guía integrada.
   - **Brillo PC y Agentes IA:** regulá la atenuación automática por monitor y personalizá la vista en vivo de agentes.

---

## Documentación técnica
Arquitectura, protocolos y compilación en [DEV_NOTES.md](DEV_NOTES.md).
