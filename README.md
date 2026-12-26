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

### Control Remoto IR, Voz y Widget
- **TV y Aire Acondicionado** por infrarrojos sin depender de la PC.
- **Comandos de voz** para controlar tu equipo, apps, juegos, búsquedas web y dispositivos del hogar.
- **Widget de inicio Android** con estado rápido del sistema y accesos directos de un toque.
- **Brillo automático adaptativo** con ajuste de intensidad y modo noche.

### Panel de control para Windows
Administrá la conexión USB/Wi-Fi, personalizá la botonera mediante arrastrar y soltar, elegí el tamaño de íconos, cambiá entre temas visuales sincronizados y configurá alertas, voz o el modo Demo desde un solo lugar.

![Panel de control en Windows](docs/screenshots/pc-dashboard.png)

---

## Instalación rápida

### Requisitos
- **Windows 10 / 11** (.NET Framework 4.x incluido).
- **Android** (APK nativo liviano o desde Chrome).
- *(Opcional)* **MSI Afterburner + RTSS**, **GPU NVIDIA** y **JDK 17 + Android SDK + Gradle** para compilar el APK.

### En 3 pasos
```powershell
git clone https://github.com/guillebrito/PCMonitor.git
cd PCMonitor
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Apk -Install -Run
```
*(Usá solo `-Run` si querés iniciar únicamente el servidor de Windows.)*

---

## Documentación técnica
Arquitectura, protocolos y compilación en [DEV_NOTES.md](DEV_NOTES.md).
