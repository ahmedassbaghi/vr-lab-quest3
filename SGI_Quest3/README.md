# SGI Quest 3 - entorno del laboratorio

**Nuevo:** el jardin de recuerdos esta en **Assets/Scenes/MemoryGarden.unity**. Menu **PRISMA > Abrir jardin de recuerdos** y despues Play. Consulta **JARDIN_DE_RECUERDOS.md**.

Demo inicial **PRISMA**: una estacion con dos botones, AMBAR y CIAN, que activan un nucleo y dan feedback de color, pulso, sonido y contador. Ver **COMO_PROBAR.md** para probarla con raton o visor. Se conserva tambien la escena oficial de la plantilla VR.

## Versiones que aparecen en la guia

- Unity 6.5 **6000.5.0f1** (paginas 7, 8 y 14).
- Meta XR SDK **205.0.0** (paginas 10 y 11).
- Modulos: Android Build Support, OpenJDK, Android SDK & NDK Tools e iOS Build Support (pagina 7).
- Plantilla **VR**, OpenXR y destino Meta Quest / Android.

La guia no muestra la version de la plantilla ni de cada paquete Unity. Este proyecto usa la plantilla oficial VR **10.0.0**, compatible segun sus metadatos con Unity 6000.3.11f1 o posterior. Las dependencias se fijan en Packages/manifest.json y Packages/packages-lock.json. Esto reproduce las versiones explicitas del documento, pero no permite garantizar que cada paquete secundario coincida con el aula sin el manifest del proyecto del profesor.

Meta All-in-One 205 instala Core, Interaction, Interaction Essentials, Haptics, MR Utility Kit y Platform 205.0.0; Audio 85.0.0 y Voice 85.0.1 son las versiones declaradas por el propio paquete 205.

Herramientas del editor instalado: OpenJDK 17.0.18+8, NDK r27c (27.2.12479018), CMake 3.22.1, SDK Build Tools y Platform Tools 36.0.0, plataformas Android 34 y 36, Command Line Tools 16.0. Se utiliza la combinacion suministrada por Unity 6000.5.0f1.

## Abrir

Abre esta carpeta en Unity Hub con **6000.5.0f1**. La escena inicial es Assets/Scenes/PrismaDemo.unity. Pulsa Play y prueba los dos botones con el raton en la pestana Game; sin un visor conectado se activa automaticamente la vista local. No aceptes actualizar el editor ni los paquetes para trabajar con las versiones del aula.

La configuracion Quest usa OpenXR, Android ARM64 e IL2CPP. La configuracion se aplica mediante Assets/Editor/SGILabSetup.cs en modo batch, incluyendo las correcciones automaticas del Project Setup Tool de Meta 205.

Para trasladar el proyecto, conserva Assets, Packages y ProjectSettings. Library, Temp y Logs se regeneran.

## Simulador local

Se ha descargado el instalador oficial **Meta XR Simulator 205.0**, firmado por Meta, en C:/Users/yosoy/Downloads/meta_xr_simulator_v205.0.msi. La instalacion quedo pendiente al cancelarse el permiso de administrador de Windows. Ejecuta ese MSI, acepta la elevacion y reinicia Unity cuando termine. Usa el instalador 205: el enlace automatico del SDK ahora entrega 207.

## Certificados en este ordenador

Avast inspecciona las conexiones HTTPS. Para permitir descargar paquetes sin desactivar la verificacion TLS, se exportaron las CA que Windows ya considera fiables a %LOCALAPPDATA%/Unity/config/windows-trusted-cas.pem, y se configuro NODE_EXTRA_CA_CERTS para este usuario. Reinicia Unity Hub si lo abres desde una sesion anterior a ese cambio. Esta configuracion es local y no se lleva al aula.

## Alcance

Esta primera version incluye los dos botones y su feedback. La navegacion, seleccion y manipulacion propias del trabajo se desarrollaran sobre esta base. No se ha verificado en un Meta Quest fisico.

Preparacion del entorno y primera demo asistidas por Codex; conservar esta informacion para la disclosure notice de la entrega.
