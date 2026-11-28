# Third-party source

The ASUS keyboard protocol and the primary/legacy endpoint sequence in
`AsusKeyboardProtocol.cs` and `AsusKeyboard.cs` are adapted from G-Helper
by Serge (seerge) and its contributors. AMBIENT. distributes the source under
GPL-3.0-only. The full GNU General Public License version 3 is in [LICENSE](LICENSE).

The following upstream files are pinned to commit
`f4b1435fecdee4b6bf4e9c0efa1d25944a8237b6`.

- [AsusACPI.cs](https://github.com/seerge/g-helper/blob/f4b1435fecdee4b6bf4e9c0efa1d25944a8237b6/app/AsusACPI.cs)
- [USB/Aura.cs](https://github.com/seerge/g-helper/blob/f4b1435fecdee4b6bf4e9c0efa1d25944a8237b6/app/USB/Aura.cs)
- [Upstream license](https://github.com/seerge/g-helper/blob/f4b1435fecdee4b6bf4e9c0efa1d25944a8237b6/LICENSE)

A self-contained Windows build also bundles Microsoft .NET. Its license and
third-party notices accompany the executable in the distribution.

The desktop application references the following MIT-licensed libraries.
Their license texts are included in the [licenses](licenses) folder.

- [Vortice.Windows 3.8.3](https://github.com/amerkoleci/Vortice.Windows/tree/9e609cb9439c9872aa1b339f177e40ec96f77239), including Direct3D 11 and DXGI
- [Vortice.Mathematics 2.1.0](https://github.com/amerkoleci/Vortice.Mathematics/tree/fa05ec6dcba48f3f7331791da6dc7f3d866b2ad6)
- [SharpGenTools 2.4.2-beta](https://github.com/SharpGenTools/SharpGenTools/tree/6990bcafe124a4c22515ad19cee5a081da8db67b), including runtime and COM interop
- [NAudio 2.2.1](https://github.com/naudio/NAudio/tree/v2.2.1), including Core and WASAPI
