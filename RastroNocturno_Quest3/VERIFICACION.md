# Verificación de Rastro nocturno

24 de noviembre de 2026 · Unity 6000.5.0f1

La prueba automática reprodujo una secuencia de cobertura, cambio de posición, aparición, apuntado, recarga y marcaje. Se ejecutó en el reproductor de Windows sin gráficos y se repitió al grabar desde su cámara.

| Misión | Marcas | Disparos | Resultado |
| --- | ---: | ---: | --- |
| Primer rastro | 1 | 2 | Completada |
| Entre coberturas | 1 | 2 | Completada |
| Doble registro | 2 | 3 | Completada |

En las tres misiones se confirmó un tiro bloqueado por el mobiliario. Los cuatro marcajes se registraron tras desplazar la cámara en la escena simulada y tras la salida del animal del escondite. En el vídeo se revisaron el texto, el volumen del modelo a ambos lados de la cobertura y el impacto. El montaje contiene 573 fotogramas del juego y audio sincronizado a los eventos registrados.

La build Android terminó correctamente desde una copia con los mismos scripts, shaders y modelo que se usaron en el vídeo. Se verificó la firma APK v2, la integridad del paquete y la presencia de las bibliotecas ARM64 de OpenXR, XR Hands e IL2CPP. El manifiesto declara permiso de escena y funciones de visor y manos.

El visor físico no apareció en ADB durante la prueba inicial. El archivo MP4 muestra el laboratorio simulado. El reinicio manual queda pendiente porque el controlador de ventanas de Windows agotó el tiempo de respuesta.

## Seguimiento del 26 de noviembre

El panel se confirmó visible en el Quest 3 después de incluir el proveedor nativo de AR Foundation, evitar que la eliminación de código suprima los colliders de las primitivas y anclar el panel a la vista.

ADB confirmó los permisos de escena y manos. La APK actual declara manos como entrada requerida, contiene el proveedor nativo y se instaló correctamente. El registro del Quest confirmó datos de ambas manos y una pinza en el botón **Preparar**. Quedan pendientes el resultado del reconocimiento del aula y la partida física completa.

### Prueba del mapa y el nuevo menú

La APK actualizada está firmada con APK Signature Scheme v2. El registro del Quest confirmó pinzas en **Preparar** y **Escanear** con el nuevo menú. En la simulación de Windows volvieron a completarse las tres misiones.

Se habilitó el componente del ciclo de vida OpenXR Meta en la build. El visor pasó a iniciar los proveedores de planos y volúmenes y a emitir consultas espaciales. Horizon OS rechazó esas consultas con `ERROR_PACKAGE_UNTRUSTED (-10035)`, con el permiso de datos espaciales concedido.

La reinstalación con el verificador del sistema confirmó un fallo TLS. Al conectar con `graph.facebook-hardware.com`, el Quest recibió un certificado emitido para `portal-upcguest.upc.edu`. Se sincronizó el reloj del visor y se reprodujo el fallo de nombre del certificado. El diagnóstico de conectividad del Quest marcó UPCguest como portal cautivo. Queda pendiente repetir la verificación tras iniciar sesión en el portal desde el visor.

### Aislamiento del fallo de lectura espacial

En Ajustes del Quest se confirmó que el aula está guardada y que su vista previa contiene suelo y paredes. El visor obtuvo conectividad desde el PC por cable USB. Tras resolver el fallo TLS y reinstalar desde cero, el permiso espacial estaba concedido pero el servicio del visor seguía clasificando `com.sgi.rastronocturno` como `UNTRUSTED`.

La herramienta oficial Meta Scene Data Recorder se instaló como prueba independiente. El servicio del Quest también rechazó su consulta con `ERROR_PACKAGE_UNTRUSTED (-10035)` y el grabador no generó un archivo del aula. Tras reiniciar el visor y ejecutar nuevamente Rastro nocturno, OpenXR inició los proveedores y volvió a registrar el mismo rechazo.

Se compiló e instaló una variante de desarrollo con `DEBUGGABLE` y se confirmó el mismo error en la consulta OpenXR. Se reinstaló la APK de entrega, el permiso espacial seguía concedido y se retiraron del visor el grabador y el cliente temporal de USB. La partida en el aula queda bloqueada por el rechazo del servicio espacial del visor.
