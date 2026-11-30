Wall Carvings
=============

Bespoke carvings for wall nodes (designer: wall node > Carving).

- Put each carving's normal map here as a PNG with transparency.
  Clear parts leave the wall as it was; elsewhere the carving's relief
  takes the place of the tiled grid normal map.
- Pictures in this folder import as linear colour with transparency kept
  (WallCarvingImport). Don't set them to Normal Map: that drops the transparency.
- Normal map colours as the tiled ones: red = right, green = up.
- Add each one to WallCarvingLibrary.asset (name + normal map). The designer
  makes the library here the first time a node's Carving is ticked.
