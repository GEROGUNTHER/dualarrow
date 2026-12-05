# DualArrow

**Hasta 4 mouse y 4 teclados, cada uno con su propio cursor, en una misma PC con Windows 11.**
Para jugar o trabajar en equipo: cada persona con su mouse, su teclado y su color.

![Ícono de DualArrow](assets/logo.png)

## Descargar e instalar

1. Entrá a **[Releases](../../releases/latest)** y descargá `DualArrow.zip`.
2. Clic derecho sobre el ZIP → *Extraer todo...*
3. Doble clic en `instalar.bat`. Crea el acceso directo en el Escritorio y abre la app.

No hace falta instalar nada más: el instalador usa el compilador de C# que ya trae Windows.
Las versiones siguientes se actualizan solas desde el panel de la app.

## Qué hace

- Un cursor de color por cada mouse (hasta 4), con color, velocidad y tamaño propios.
- Teclado doble: cada teclado escribe en la ventana de su usuario.
- Clic por turnos, o **Modo Simultáneo** (experimental) para clics y arrastres a la vez en ventanas distintas.
- Detecta cuántos mouse y teclados hay conectados.
- **Emergencia:** `Ctrl + Alt + Esc` cierra DualArrow y todo vuelve a la normalidad.

Más detalles en [LEEME.txt](LEEME.txt).

## Limitaciones

- Juegos que leen el mouse directo (por ejemplo, shooters) mueven una sola cámara con todos los mouse.
- Programas abiertos como administrador necesitan que DualArrow también se abra como administrador.
