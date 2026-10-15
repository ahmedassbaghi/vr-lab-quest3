# PRISMA - primera demo

Una estacion cromatica: dos botones activan un nucleo de energia. AMBAR y CIAN cambian el color del nucleo, su luz y las bandas del suelo. El nucleo hace un pequeno pulso, suena una nota y aparece un contador. La diferencia de tono y el texto permiten reconocer el estado ademas del color.

## Verla ahora en el ordenador, sin visor

1. En Unity Hub, abre **SGI_Quest3** con **6000.5.0f1**. Si Hub estaba abierto antes de preparar el entorno, reinicialo; tambien puedes usar Abrir-Proyecto.ps1.
2. En Project, abre **Assets > Scenes > PrismaDemo** con doble clic.
3. Pulsa el triangulo **Play** de la barra superior.
4. Abre la pestana **Game** y espera unos dos segundos. Aparecera la vista local con los botones **01 AMBAR** y **02 CIAN**.
5. Haz clic con el raton en cada boton. Observa el color del nucleo, el pulso y el contador. Puedes pulsar varias veces el mismo boton: el contador debe seguir aumentando.
6. Pulsa Play de nuevo para parar. La siguiente ejecucion comienza en estado neutral y con el contador en cero.

Esta vista local reproduce la escena y la logica de feedback. No simula el seguimiento ni los mandos del visor. No necesita instalar Meta XR Simulator para probar estos dos botones.

Si no se oye el tono, comprueba el volumen de Windows y que **Mute Audio** de la pestana Game este desactivado. Para ver la vista completa, usa Game > resolucion/aspecto **16:10** o **Free Aspect**, y activa Maximize On Play si lo prefieres.

## Con Meta Quest 3

Conecta el visor mediante Quest Link, inicia Link y selecciona el runtime OpenXR de Meta. Abre PrismaDemo y pulsa Play. Si Unity detecta un visor OpenXR activo, activa el XR Origin y los botones del panel dentro del mundo. Apunta con el rayo del mando y pulsa el gatillo. La demo solicita tambien un breve pulso haptico si el mando lo permite. Esta interaccion queda pendiente de verificar en un visor fisico.

Para una aplicacion Android independiente, utiliza Build Profiles > Meta Quest / Android, con ARM64 e IL2CPP. Esta primera version no incluye un APK generado.

## Meta XR Simulator 205, opcional

El instalador **C:/Users/yosoy/Downloads/meta_xr_simulator_v205.0.msi** esta descargado y firmado por Meta. La instalacion anterior se cancelo en el permiso de administrador. Para usarlo, ejecuta ese MSI, acepta el permiso de Windows y reinicia Unity. En el menu Meta > Meta XR Simulator, activa el simulador y entra en Play. Utiliza los controles que muestra el propio simulador para apuntar y pulsar el gatillo. Usa la version **205.0**, igual al SDK del proyecto; el enlace automatico del SDK ahora entrega 207.

## Alcance de esta version

Esta demo implementa solo los dos botones y su feedback. Es una base para ampliar con navegacion, seleccion y manipulacion propias. Se conservan las versiones de Unity y Meta indicadas por la guia. La escena original de la plantilla sigue disponible como SampleScene.

Preparacion del entorno y primera demo asistidas por Codex; incluirlo en la disclosure notice de la entrega.

## Nueva experiencia: jardin de recuerdos

Pulsa Ctrl+R en Unity, espera a que compile y abre PRISMA > Abrir jardin de recuerdos. Pulsa Play y selecciona Game. La escena genera el jardin al iniciar Play. Consulta JARDIN_DE_RECUERDOS.md para los controles y la solucion.
