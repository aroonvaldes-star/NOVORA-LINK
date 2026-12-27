# Pruebas, Instalador, Apple y Scripts

[← Volver al índice](index.md)

## Pruebas automatizadas (`tests/`) — 210 nodos

| Módulo | Nodos |
| --- | ---: |
| `WINDOWS` | **101** |
| `APPLE` | **39** |
| `LINUX` | **37** |
| `Common` | **33** |

- **Tests ↔ Windows:** **234** enlaces reales.
- **Tests ↔ Linux:** **166** enlaces reales.

## Instalador (`src/INSTALLER/`) — 45 nodos
- Asistente multiplataforma de instalación de NOVORA-LINK e `Installer/NOVORA.Installer.iss` (Inno Setup para Windows).

## Apple (`src/APPLE/`) — 12 nodos
- Módulo puente inicial para soporte Apple.

## Scripts y configuración raíz (`scripts/` + raíz) — 777 nodos
- Scripts de compilación/empaquetado (`Build-All-Installers.*`, `Test-NOVORA.sh`, `Verify-*`, `Build-Windows-From-Linux.sh`).
- Archivos de configuración, workflows de GitHub Actions y utilidades del repositorio.

> Ver también: [Índice](index.md) · [Arquitectura general](arquitectura.md) · [Glosario](glosario.md)
