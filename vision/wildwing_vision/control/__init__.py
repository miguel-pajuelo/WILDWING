"""
Control del pájaro por visión (en desarrollo).

Aquí va lo que convierte la cámara en órdenes de vuelo:
    - tracker corporal con bounding box,
    - clasificación de gestos (aleteo, picado, giro, freno, planeo),
    - envío del resultado a Unity por UDP.

El receptor de Unity (UdpBirdInputSource.cs) vive en el proyecto de Unity, en Assets/Scripts/Bird/Input/.
"""
