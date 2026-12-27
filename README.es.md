# Gaming Monitor

**Tu PC de un vistazo, en la barra de Windows.** Temperaturas, memoria y cuánta batería les queda a tu mando, tu ratón y tus cascos sin cable. Con apagado programado y un Modo Juego que libera memoria antes de jugar.

🇬🇧 [Read in English](README.md)

### [⬇ Descargar la última versión](../../releases/latest)

![Gaming Monitor](docs/screenshots/overview.es.png)

## Qué hace

- **En tu barra de tareas.** Temperatura y uso del procesador y de la gráfica, RAM, VRAM, dispositivos USB, pantallas y Bluetooth. Pasa el ratón por encima y sale una tarjeta con los detalles. Tú eliges qué se ve y en qué orden.
- **Baterías.** Mandos, ratones, teclados y cascos inalámbricos, con historial y tiempo que les queda. Una batería solo ocupa sitio mientras ese aparato está conectado.
- **Widgets flotantes.** Lo mismo, en cualquier parte de la pantalla, juntos o separados.
- **Apagado programado.** Apagar, reiniciar, suspender o hibernar con cuenta atrás o por días. Avisa un minuto antes y no cierra nada a la fuerza.
- **Modo Juego.** Enseña qué programas abiertos gastan memoria y cierra solo los que tú marques, con cuidado.
- **Tus colores.** Multicolor pastel, cristal, oscuro o claro. Cada indicador puede tener su color.
- **Avisos.** Batería baja, temperatura alta, memoria casi llena.

| | |
|---|---|
| ![Barra y widgets](docs/screenshots/taskbar.es.png) | ![Apariencia](docs/screenshots/appearance.es.png) |
| ![Dispositivos](docs/screenshots/devices.es.png) | ![Apagado y Modo Juego](docs/screenshots/windows.es.png) |

*Los números de estas fotos son de ejemplo.*

## Qué baterías puede leer

| Aparato | Cómo |
|---|---|
| Mandos de Xbox y compatibles | Exacta por Bluetooth; cuatro niveles con el adaptador USB, porque Windows no da más |
| DualSense, DualSense Edge y DualShock 4 | Por cable. Por Bluetooth, solo mientras un juego o Steam usa el mando en modo completo |
| Ratones, teclados y cascos Logitech | Con su receptor USB o por cable (modelos con HID++ 2.0) |
| Ratones y teclados Razer | Con su receptor USB o por cable |
| Otros ratones, teclados y cascos | Por Bluetooth LE, si el aparato dice su batería |

Leer ratones Logitech y Razer es nuevo en esta versión y no se ha probado con todos los modelos. Si el tuyo no sale, abre un *Issue* con su nombre exacto.

## Instalar

1. Descarga el ZIP desde **Releases**.
2. Saca la carpeta entera donde quieras. No abras el programa desde dentro del ZIP.
3. Abre `GamingMonitor.exe`.

Necesitas Windows 10 (2004 o posterior) o Windows 11, de 64 bits, y el [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/es-es/download/dotnet/10.0). Si te falta, Windows te avisa y te da el enlace.

El programa no tiene firma digital, así que Windows SmartScreen puede avisar la primera vez.

**Idioma:** español e inglés. Se cambia en *Alertas y Ajustes → Idioma*.

### Si la temperatura del procesador pone «N/D»

Ese sensor necesita [PawnIO](https://github.com/namazso/PawnIO.Setup/releases), un controlador gratuito, y permiso de administrador. Pulsa la temperatura y el programa te lo explica. Todo lo demás funciona sin eso.

## Privacidad

Sin cuentas, anuncios ni seguimiento. Tus lecturas y ajustes se quedan en tu PC, en `%LocalAppData%\PinkTaraStudio\GamingMonitorPublic`. Lo único que pregunta a internet es si Windows tiene actualizaciones, a través del propio Windows.

## Desinstalar

Desactiva *Iniciar automáticamente con Windows* en los ajustes, elige *Salir* en el icono junto al reloj y borra la carpeta.

## Compilarlo

Con el [SDK de .NET 10](https://dotnet.microsoft.com/es-es/download/dotnet/10.0):

```
dotnet publish src/GamingMonitor.App -c Release -o out
```

El español es el texto original; el inglés está en `Services/L.English.cs`.

## Créditos y licencia

Hecho por **PinkTara Studio**. El código se escribió con asistentes de IA, entre ellos Claude (Anthropic).

Licencia [GPL-3.0](LICENSE). Usa trabajo de otras personas, que está en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Windows, Xbox, PlayStation, Logitech y Razer son de sus dueños; este proyecto no tiene relación con ellos.
