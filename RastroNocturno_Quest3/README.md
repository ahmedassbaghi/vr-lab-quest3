# Rastro nocturno

Experiencia de rastreo y disparo virtual en realidad mixta. Un lince entra y sale de cobertura. Cambiar físicamente de ángulo abre una ventana de marcaje. La campaña tiene tres misiones, con un segundo marcaje desde otro ángulo en la última.

## Preparación y controles

- Abre el proyecto con Unity 6000.5.0f1 y la escena `Assets/Rastro/RastroNocturno.unity`. Si acabas de crear una copia sin escena, usa **Rastro nocturno → Preparar escena**.
- En el editor, entra en Play. **Enter** prepara y confirma, **WASD** cambia de posición, el **ratón** apunta, el **clic izquierdo** dispara, **R** recarga y **Esc** pausa. También se pueden pulsar los controles de la tarjeta en pantalla.
- En Quest, activa el seguimiento de manos y utiliza una sola mano para el menú. Apunta hasta que se ilumine el botón y junta índice y pulgar. Si ya configuraste el espacio, mira el estado de suelo, planos y muebles en el panel y pulsa **Preparar**. Usa **Escanear** si necesitas solicitar la captura al visor.
- Pulsa **Comenzar** cuando la zona esté lista. Basta un paso lateral libre alrededor de una cobertura reconocida. Si solo hay uno, en la última misión vuelve primero al círculo de inicio y después al lateral para el segundo encuentro.
- Camina hasta el círculo indicado. Apunta con la mano dominante, acerca la otra mano al cuerpo frontal del emisor y realiza una pinza para disparar. Pellizca fuera del apoyo con la mano secundaria para recargar. Pellizca con las dos manos a la vez y separadas para abrir la pausa. La dificultad ajusta el tiempo, la exposición y la reacción del lince.

## Compilación

- Windows: `-executeMethod RastroBuild.Windows`.
- Quest: Unity con Android Build Support, SDK, NDK y OpenJDK. Usa `-buildTarget Android -executeMethod RastroBuild.Android`. Se genera una APK ARM64 con OpenXR.

La simulación automática se activa con `-rastro-qa`. Añade `-rastro-record <ruta absoluta>` en una ejecución con gráficos para guardar fotogramas. La compilación sin gráficos permite verificar la lógica sin usar el visor.

## Créditos

- Lince euroasiático por Grab3D, CC0 1.0. Fuente: https://grab3d.com/models/animals/lynx/. Adaptado a 28.799 triángulos y articulado para la aplicación. El animal representa un lince euroasiático.
- Concrete034 y PaintedMetal013 de ambientCG, CC0 1.0. Fuentes: https://ambientcg.com/view?id=Concrete034 y https://ambientcg.com/view?id=PaintedMetal013.
- Barlow y Barlow Condensed, SIL Open Font License 1.1. Los avisos originales se incluyen con las fuentes.
- La dirección de arte, disposición del laboratorio, emisor, articulación, audio y lógica se prepararon para esta práctica con asistencia de Codex. Los paquetes de Unity y Meta conservan sus licencias.
