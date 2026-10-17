# MemOptimizer

Diagnóstico y optimización **segura** de la memoria RAM en Windows 10/11 x64.

Trae una ventana (`MemOptimizer.exe`) y una versión de consola (`mem-optimizer.exe`).

## Qué hace

- **Encuentra por qué tu RAM rinde menos de lo que debería**: XMP/EXPO desactivado, un solo canal, módulos mezclados, poca memoria, archivo de paginación mal configurado, fugas de memoria y más. Te explica cómo arreglar cada problema.
- **Libera RAM al momento** con un clic: *Liberar RAM ahora*. Si lo prefieres, también puedes usar cada paso por separado: combinar páginas, recortar programas, vaciar cachés.
- **Controla los programas**: prioridad de memoria por programa (por ejemplo, Discord o Steam en baja mientras juegas) y programas que arrancan con Windows.
- **Prueba la RAM** con el Diagnóstico de memoria de Windows y te muestra el resultado.

## Seguridad

- El análisis solo lee: no cambia nada.
- Antes de cada acción te pide confirmación. Ninguna se ejecuta sola en segundo plano.
- Los procesos críticos de Windows nunca se tocan.
- Guarda una copia antes de cambiar la configuración y anota cada acción en `%LOCALAPPDATA%\MemOptimizer\actions.log`.
- No usa internet, no tiene telemetría y solo usa APIs de Windows.

## Descarga

Descarga `MemOptimizer.exe` desde la [última versión](https://github.com/gonzalogjuka/mem-optimizer/releases/latest) y ábrelo; no hace falta instalar nada. Si Windows muestra un aviso de SmartScreen, pulsa *Más información → Ejecutar de todas formas* (el ejecutable no está firmado).

## Uso

Abre `MemOptimizer.exe`. Analiza tu equipo al iniciarse. Para liberar RAM, ve a **Herramientas** y pulsa **Liberar RAM ahora (todo)**. Algunas acciones necesitan administrador; la app ofrece reiniciarse con esos permisos.

Desde la consola:

```powershell
mem-optimizer scan          # diagnóstico
mem-optimizer free          # liberar RAM ahora (como administrador)
mem-optimizer help          # todos los comandos
```

Todas las acciones aceptan `--dry-run` para ver qué harían sin cambiar nada.

## Compilar

Necesitas el [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
.\publish.ps1
```

Los ejecutables quedan en `dist\` y no necesitan .NET instalado.

## Licencia

[MIT](LICENSE)
