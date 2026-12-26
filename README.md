# Modo juego

Aplicación para Windows que cierra con un clic lo que consume en segundo plano y no estás usando.

![Ventana de Modo juego](imagenes/ventana.png)

## Qué hace

- **Limpiar ahora:** cierra los programas marcados que estén abiertos sin ninguna ventana.
- **Limpiar al abrir el juego:** lo hace solo cuando detecta el juego. Para eso tiene que estar abierta; al cerrar la ventana se queda junto al reloj.
- **Cerrar lo que lleve 10 minutos sin usarse:** opcional.
- **Abrir al encender el PC:** opcional.

## Qué no toca

- Lo que tenga una ventana abierta, aunque esté minimizada o en otro escritorio.
- Lo que parezca estar descargando o guardando datos.
- Windows, drivers, antivirus, VPN, gestores de contraseñas, Discord, la música de Spotify, OneDrive, MEGA y las herramientas de programar.

Los programas conocidos vienen marcados. El resto sale en la lista sin marcar, y la aplicación recuerda lo que elijas.

## Instalar

No necesita instalar nada más: usa el compilador que trae Windows (.NET Framework 4.8).

```powershell
pwsh -File compilar.ps1
```

Crea `ModoJuego.exe`, que se puede copiar a cualquier carpeta. Para que funcione el botón **Abrir launcher**, pon junto a él un archivo `launcher.txt` con la ruta del programa que quieras abrir.

## Ajustes y registros

Están en `%LOCALAPPDATA%\ModoJuego`:

- `ajustes.txt`: lo marcado y las opciones.
- `logs\AAAA-MM-DD.log`: cada limpieza y cada error. Se guardan 30 días.

## Para probar cambios

| Opción | Qué hace |
|---|---|
| `--simular` | Apunta en el registro lo que cerraría, sin cerrar nada |
| `--limpiar` | Limpia sin abrir la ventana |
| `--solo proceso1,proceso2` | Limita la lista a esos procesos |
| `--bandeja` | Arranca oculta junto al reloj |
| `--captura archivo.png` | Guarda una imagen de la ventana y termina |

La variable `MODOJUEGO_DATOS` cambia la carpeta de ajustes y registros.
