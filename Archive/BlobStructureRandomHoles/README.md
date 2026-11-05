# BlobStructure random hole placement (retired 2026-11-01)

The first version of BlobStructures placed its holes at random: Hole Count holes of one Hole Size,
stretched by Hole Stretch Variance, dropped where a Seed said, each kept Structure Trunk Min Width
from the hill's edge and from the other holes (`PlaceHoles` / `HoleFits`, 80 tries a hole, 32 points
round each checked).

Replaced on the user's ask by an authored list of holes, each with its own Offset, Size, Stretch and
Rotation. Copies of the two files as they were are kept here as .txt so Unity never compiles them.
