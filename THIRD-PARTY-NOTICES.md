# Third-party notices

Folikon itself is MIT-licensed. It includes the following material under its own terms.

## Shipped with Folikon

- **Noto Sans** (Regular, Bold, Italic, Bold Italic), Copyright 2022 The Noto Project Authors
  (https://github.com/notofonts/latin-greek-cyrillic). SIL Open Font License 1.1, see
  [OFL.txt](src/Folikon.Core/Assets/Fonts/OFL.txt). The files are unmodified.
- **Unicode Character Database** 17.0.0, as tables in `UnicodeData.g.cs`. Unicode License v3, see
  [UNICODE-LICENSE.txt](src/Folikon.Core/Text/UNICODE-LICENSE.txt).
- **Unicode Common Locale Data Repository** (CLDR) 48.0.0, as formats in `CultureData.g.cs` and,
  in Folikon.EInvoice, names of countries in `CountryNames.g.cs`. Unicode License v3, see
  [UNICODE-LICENSE.txt](src/Folikon.Core/Text/UNICODE-LICENSE.txt).
- **sRGB colour profile** (`sRGB-v2-magic.icc`) from Compact ICC Profiles by Clinton Ingram
  (https://github.com/saucecontrol/Compact-ICC-Profiles). CC0 1.0, public domain.

## Shipped with Folikon.EInvoice

- **Code lists of EN 16931** v18, as published with Factur-X 1.10.0 by FNFE-MPE and FeRD (https://fnfe-mpe.org/factur-x/),
  as codes in `CodeLists.g.cs`. Factur-X is available under the Apache License 2.0.

## Used only by the tests

- **Mustang** 2.27.0 (https://github.com/ZUGFeRD/mustangproject), downloaded when it is needed. Apache License 2.0.
- **KoSIT validator** 1.6.3 (https://github.com/itplr-kosit/validator) and its rules for XRechnung 3.0.2 of 31 August 2026
  (https://github.com/itplr-kosit/validator-configuration-xrechnung), downloaded when they are needed. Apache License 2.0.

- **Source Sans 3**, Copyright 2010-2024 Adobe. SIL Open Font License 1.1, see
  [SourceSans3-LICENSE.md](tests/assets/SourceSans3-LICENSE.md).
- **PngSuite**, Copyright Willem van Schaik 1996, 2011. Free to use, copy, modify and distribute, see
  [PngSuite.LICENSE](tests/assets/PngSuite/PngSuite.LICENSE).
- **Test files of resvg** (https://github.com/linebender/resvg, commit fd65c74), Copyright 2017 the Resvg Authors. MIT or Apache
  License 2.0, see [resvg-LICENSE.txt](tests/assets/svg/resvg-LICENSE.txt). SVG files and pictures of how they should look.
