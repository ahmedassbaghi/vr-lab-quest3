# PRISMA: el jardin dormido

Primera estacion completa del laboratorio de restauracion de recuerdos. Conserva Unity 6000.5.0f1 y Meta XR 205.0.0; no anade paquetes.

## Abrir y jugar

1. En Unity, pulsa Ctrl+R y espera a que termine de compilar.
2. Menu **PRISMA > Abrir jardin de recuerdos**.
3. Pulsa **Play** y abre **Game**. Sin visor, la vista local se activa en unos dos segundos.

La nueva escena es **Assets/Scenes/MemoryGarden.unity**. La demo de dos botones se conserva en PrismaDemo.

## Objetivo

Devuelve la vida al jardin colocando el cristal en el receptor luminoso. Hay cuatro condiciones visibles: posicion, orientacion, tamano y color. No basta con acercarlo: el jardin se restaura cuando las cuatro coinciden y has soltado el cristal.

## Con raton y teclado

- Arrastra el cristal cian con el boton izquierdo hasta la silueta. Sigue al cursor conservando su distancia a la camara y su tamano. Al soltar cerca de la silueta, se ajusta la posicion al receptor; las otras condiciones se comprueban por separado.
- **AMBAR / CIAN** cambian su color.
- **GIRO +/-15** y **INCLINAR +/-15**, o las teclas **Q/E** y **R/F**, ajustan su orientacion.
- El deslizador **TAMANO**, o la rueda del raton tras seleccionar el cristal, lo escala entre 0.28 y 0.65. La rueda no cambia el tamano mientras arrastras.
- **ACERCAR AL RECEPTOR** es una ayuda de la vista local para trasladarlo. No corrige el color, la orientacion ni el tamano.
- La configuracion correcta es **ambar**, giro **45 grados**, inclinacion **15 grados** y tamano **0.46**. Desde la pose inicial: tres pulsaciones en GIRO +15 y una en INCLINAR +15.
- **ENTRADA / JARDIN** trasladan la camara con una breve transicion.
- Cambia a **NAVEGACION: CONTINUA** para moverte con **WASD**. Mantener el boton derecho y mover el raton permite mirar. Ajusta la velocidad en el panel.
- **REINICIAR RECUERDO** devuelve el cristal a su soporte y apaga el jardin.

## Con las Quest

Con Quest Link y un runtime OpenXR activo, la escena activa el XR Origin de la plantilla. Los botones estan en un panel dentro del mundo.

- Apunta al cristal y aprieta el agarre para cogerlo; mueve y gira el mando para colocarlo.
- Puedes cogerlo con dos mandos. Separarlos o acercarlos modifica el tamano, limitado al intervalo indicado. Es una funcion propia de esta estacion.
- Mientras esta cogido, el stick derecho tambien ajusta giro y tamano. El giro de navegacion se pausa durante el agarre.
- Suelta el cristal dentro del receptor. La restauracion exige las cuatro condiciones correctas.
- En modo teletransporte, utiliza el interactor de teletransporte del rig sobre el suelo; las vistas ENTRADA y JARDIN tambien estan disponibles en el panel.
- En modo continuo, utiliza el stick izquierdo. Configura velocidad y giro suave o por pasos de 30 grados.

La manipulacion y navegacion con un visor fisico todavia necesitan validacion con el hardware del aula.

## Feedback

El panel indica cada condicion con texto y color. La silueta cambia cuando el encaje es completo. El cristal se ilumina al apuntar o seleccionarlo. Hay tonos al cambiar el color, alcanzar condiciones y restaurar; se solicitan impulsos hapticos si los mandos los soportan. Al restaurar, aparecen hojas verdes, flores ambar, luz y una pequena mariposa animada. La escena puede reiniciarse para repetir la tarea.

## Diseno y alcance

La primera version usa geometria generada por codigo, sin modelos externos. Incluye una estacion; no se han creado todavia los recuerdos de la ciudad y del fondo marino ni se ha generado un APK. El enunciado se utiliza como referencia para navegacion, seleccion, manipulacion y control. No se han realizado entregas ni otras acciones del documento.

Desarrollo asistido por Codex. Conservar esta informacion en la disclosure notice del trabajo.
