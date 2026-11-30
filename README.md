# VR LAB · Unity y Meta Quest 3

Cinco proyectos independientes para la práctica de interacción 3D. Abre cada carpeta como un proyecto distinto desde Unity Hub.

| Proyecto | Contenido | Guía |
| --- | --- | --- |
| `SGI_Quest3` | PRISMA: jardín de recuerdos y demo inicial de dos botones | [Jardín de recuerdos](SGI_Quest3/JARDIN_DE_RECUERDOS.md) |
| `Tirachinas_Quest3` | Campo de tiro con carga, tensión, proyectiles físicos, tres niveles y ajustes ocultables | [Controles y apertura](Tirachinas_Quest3/README.md) |
| `Clasificacion_Quest3` | Sencillo: clasifica seis paquetes por su forma en dos bandejas | [Guía de clasificación](Clasificacion_Quest3/README.md) |
| `Taller_Quest3` | Intermedio: instala componentes, regula presión y activa una estación | [Guía del taller](Taller_Quest3/README.md) |
| `RastroNocturno_Quest3` | Rastreo de un lince con manos, cobertura y tres misiones | [Guía](RastroNocturno_Quest3/README.md) · [Vídeo de simulación](RastroNocturno_Quest3/Rastro_Nocturno_Demo.mp4) |

## Abrir en otro ordenador

1. Clona o descarga este repositorio.
2. Instala **Unity 6000.5.0f1 (Unity 6.5)** desde Unity Hub.
3. En Hub selecciona **Add → Add project from disk** y elige una de las carpetas de proyecto, no la raíz del repositorio.
4. Espera a que Unity descargue las dependencias y regenere la caché.
5. Abre la escena desde el menú **PRISMA**, **TIRACHINAS**, **PRÁCTICA** o **Rastro nocturno**, según el proyecto, y pulsa **Play → Game**.

Las dependencias de XR y sus versiones están en los manifiestos de `Packages` de cada proyecto. Rastro nocturno usa Unity OpenXR, Unity OpenXR Meta y AR Foundation. Para compilar para Quest instala Android Build Support con SDK/NDK y OpenJDK.

Se incluyen los archivos de los proyectos y sus metadatos. Se excluyen `Library`, `Temp`, `Logs`, compilaciones y preferencias locales. Las pruebas de escritorio están documentadas dentro de cada proyecto; la validación con visor físico queda pendiente.

Desarrollado con asistencia de Codex. Los recursos de Unity y Meta conservan sus licencias y avisos originales.
