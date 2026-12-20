This project generates code from the Unicode tables.
Run it from a directory that contains these Unicode data files (replace <version> with the Unicode version, e.g. 18.0.0):
- IdnaMappingTable.txt       https://www.unicode.org/Public/<version>/idna/IdnaMappingTable.txt
- DerivedCombiningClass.txt  https://www.unicode.org/Public/<version>/ucd/extracted/DerivedCombiningClass.txt
- ArabicShaping.txt          https://www.unicode.org/Public/<version>/ucd/ArabicShaping.txt
- DerivedBidiClass.txt       https://www.unicode.org/Public/<version>/ucd/extracted/DerivedBidiClass.txt

All four files must be from the same Unicode version.

It writes these files to the working directory; copy them to src/Dubzer.WhatwgUrl/Uts46/:
- IdnaMappingTable.g.cs  IDNA mapping table
- UnicodeTables.g.cs     virama set, Arabic joining types and bidi classes