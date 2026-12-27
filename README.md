# PCMonitor

**Tu celular Android convertido en la pantalla secundaria definitiva para tu escritorio.**

PCMonitor reúne monitoreo de hardware en vivo, una botonera personalizable, control de música, Discord, clima, fútbol en tiempo real, comandos de voz, widget de inicio y control remoto infrarrojo en una interfaz **OLED** diseñada para vivir junto a tu monitor.

![Botonera OLED de PCMonitor](docs/screenshots/phone-deck.png)

---

## Qué incluye

### Botonera OLED y Lanzador de Juegos
Accedé a tus apps, macros, controles del celular y audio en un toque, con vista normal o compacta al contraer el reproductor. Reuní todos tus juegos instalados en un solo lugar (Steam, Xbox, Epic, EA y Ubisoft) con detección automática del juego abierto y su launcher.

### Monitoreo de hardware en tiempo real
Seguí **CPU, GPU, VRAM, RAM, red, discos y FPS** con gráficos fluidos, alertas configurables e historial automático de temperaturas.

![Monitoreo de rendimiento en vivo](docs/screenshots/phone-performance.png)

### Reloj, Clima y Fútbol en vivo
Funciona incluso con la PC apagada: reloj, pronóstico animado, resultados en vivo, torneos y **Modo Estadio** con alertas por equipo favorito.

![Clima y fútbol en tiempo real](docs/screenshots/phone-weather-futbol.png)

### Control Remoto IR, Voz, Audio y Widget
- **TV y Aire Acondicionado** por infrarrojos sin depender de la PC, con múltiples temporizadores programables de encendido y apagado.
- **Bluetooth de la PC:** controlá el adaptador, conectá o desconectá equipos emparejados y buscá dispositivos nuevos para vincularlos desde el celular.
- **Audio y micrófono del celular:** mezclador por aplicación, cambio de salida y opción para usar tu celular como micrófono de la PC.
- **Comandos de voz** para controlar tu equipo, apps, juegos, búsquedas web y dispositivos del hogar.
- **Widget de inicio Android** con estado rápido del sistema y accesos directos de un toque.
- **Brillo automático adaptativo** en el celular y sincronizado con tus pantallas de la PC, con ajuste individual por monitor y velocidad de transición configurable.
- **Salud y alertas de batería del celular** accesibles desde cualquier pantalla, con temperatura, estado de carga y avisos térmicos configurables.

### Agentes de IA en vivo
Seguí en tiempo real la actividad de tus agentes de Antigravity en una vista superpuesta no invasiva sobre cualquier pantalla, con resumen de contexto, consumo de tokens y alertas de cuota o saturación.

![Monitor de agentes de IA en vivo](docs/screenshots/phone-agents.png)

### Panel de control para Windows
Administrá la conexión USB/Wi-Fi, personalizá la botonera mediante arrastrar y soltar, elegí el tamaño de íconos, cambiá entre temas visuales sincronizados y configurá brillo por pantalla, agentes de IA, alertas, voz o el modo Demo desde un solo lugar.

![Panel de control en Windows](docs/screenshots/pc-dashboard.png)

---

## Qué necesitás (Requisitos)

**Obligatorios:**
- **PC con Windows 10 u 11.**
- **Celular Android** (recomendado con la app nativa instalada; también se puede abrir desde Chrome).
- **Cable USB** para la conexión más estable (o ambos dispositivos en la misma red Wi-Fi).

**Opcionales (para desbloquear extras):**
- **MSI Afterburner + RTSS:** muestra FPS y temperaturas detalladas de CPU.
- **Emisor infrarrojo (IR) en el celular:** necesario para controlar TV y aire acondicionado.
- **Discord:** para usar el control de voz y volumen por participante.
- **JDK 17 + Android SDK:** solo si querés compilar e instalar el APK desde cero.

---

## Instalación paso a paso

1. **Descargá el proyecto** (botón verde *Code → Download ZIP* y descomprimilo, o usá `git clone`):
   ```powershell
   git clone https://github.com/guillebrito/PCMonitor.git
   cd PCMonitor
   ```
2. **Prepará el celular** *(solo si vas a instalar la app por USB)*:
   - En Android abrí **Ajustes → Acerca del teléfono** y tocá **7 veces** en *Número de compilación*.
   - Entrá a **Opciones de desarrollador**, activá **Depuración USB**, conectalo a la PC y aceptá el permiso en la pantalla.
3. **Compilá e iniciá todo** desde PowerShell dentro de la carpeta `PCMonitor`:
   ```powershell
   # PC + APK Android instalado y abierto automáticamente
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -Apk -Install -Run
   ```
   *(Si solo querés correr el programa en Windows y abrirlo desde el navegador del celular, ejecutá únicamente `-Run`.)*

---

## Primer uso (en 2 minutos)

1. **Conectá ambos equipos:** al iniciar `PCMonitor.exe`, el celular se vincula automáticamente por USB (si usás Wi-Fi, copiá la dirección que aparece en la pestaña *Estado*).
2. **Abrí el panel de Windows:** buscá el ícono de **PCMonitor** en la bandeja del sistema (junto al reloj).
3. **Personalizalo a tu gusto:**
   - **Estado:** elegí tu **tema visual** (se sincroniza al instante con el celular) y el inicio automático con Windows.
   - **Botonera:** arrastrá botones para ordenarlos, sumá tus apps o accesos favoritos y elegí el tamaño de los íconos.
   - **Clima y Fútbol:** configurá tu ciudad y tus equipos favoritos para recibir alertas.
   - **Alertas y Voz:** ajustá los avisos de hardware y batería del celular, y activá o desactivá los disparadores de voz.
   - **Brillo PC y Agentes IA:** regulá la atenuación automática por monitor y personalizá la vista en vivo de agentes.
4. **Sumá el widget (opcional):** mantené apretada la pantalla de inicio del celular → **Widgets** → **PCMonitor**.

---

## Documentación técnica
Arquitectura, protocolos y compilación en [DEV_NOTES.md](DEV_NOTES.md).
