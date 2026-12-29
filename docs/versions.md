# Versions

Folikon uses [semantic versioning](https://semver.org): `1.4.2` means main version 1, new features 4, corrections 2. This
page says what that means for a library that creates documents.

## What stays the same within a main version

- **Your code compiles and runs.** Public types, members, names of parameters and default values stay. A
  [list of all of them](../tests/Folikon.Tests/Api/Folikon.txt) is part of the tests, so none can change by accident.
- **Your documents look the same.** Sizes, colours, distances and line breaks only change if they were wrong, for example if
  text was cut off. The change log names every such correction.
- **The standards.** Every document conforms to PDF/A-3a and PDF/UA-1.
- **What is an error.** Something that worked does not become an error, unless the file was wrong.
- **The codes of messages,** such as `FOL010`. Programs can check for them.

## What can change at any time

- **The bytes of a file.** The same version of Folikon and .NET gives the same bytes for the same input, on every
  system. A new version can compress better or order things differently. Do not compare files of two versions byte by byte.
- **The texts of messages.** They get clearer. Use the codes in programs, not the texts.
- **New warnings.** A new version can notice something that an older one did not.
- **Speed and memory.** They are measured before each release; see [Speed](speed.md).
- **Classes in `Folikon.Core` and `Folikon.Layout` that are not public.** Do not reach them by reflection.

## .NET versions

Folikon needs .NET 10. A later 1.x can also support newer versions, but does not drop .NET 10 while Microsoft supports it.

## Folikon.EInvoice

The formats Factur-X and ZUGFeRD get a new version about twice a year. `Folikon.EInvoice` follows with a new minor
version, before the new format is required. The package always creates the current format, so update it when the change log
says that a date is approaching. It works with every `Folikon` of the same main version that is at least as new as the one
it was built with.

XRechnung changes less often, and an old and a new version can be valid at the same time. `ToXRechnung` and `SaveXRechnung` write
version 3.0, which is valid until at least 31 July 2027. Version 4.0 will get methods of its own, so that you decide when to change.

## Corrections

The latest 1.x gets corrections. When version 2 appears, 1.x gets corrections for security and for wrong documents for at
least another year.
