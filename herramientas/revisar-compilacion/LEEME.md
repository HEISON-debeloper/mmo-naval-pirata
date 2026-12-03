# Revisar compilación sin Unity

`bash herramientas/revisar-compilacion/revisar.sh` compila `Assets/Scripts` (menos `Editor/`) contra las DLL reales de Unity del `ProjectVersion.txt` y el Input System del `manifest.json`. No abre Unity ni necesita licencia: sirve para revisar desde una sesión en la nube que no haya errores antes de subir.

Límites: no compila los scripts de `Editor/`, usa un stub para URP (`urp-stub.cs.txt`; si el código usa algo nuevo de URP, agrégalo ahí) y no prueba el juego: eso se hace en Unity.
