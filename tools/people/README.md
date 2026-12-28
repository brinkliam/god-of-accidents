# Where the villagers come from

`Assets/GodOfAccidents/Resources/People/people.bytes` holds two bodies, their clothes, hats, tools and loads, and every
movement as a table of bone poses. It is made here. Licences: `docs/ASSET_LICENSES.md`.

- `src/`: the two bodies (MPFB2/MakeHuman, CC0) at two levels of detail, with bones and region colours.
  `mid_people.py` (Blender) made the middle one from the full bodies.
- `poses/`: every movement as bone matrices, 24 a second. `godot/bake.gd` (Godot 4.7) made them from the Mesh2Motion clips
  (CC0): it fits the clips to these bodies and plants the feet so that they do not slide.
- `wardrobe.py`: clothes, hats, tools and loads, built around the bodies in code.
- `pack_people.py`: puts everything into the one file. `measure.py` prints where hands and heads are.

To change clothes or tools, edit `wardrobe.py` and run (Python with numpy and Pillow, about half a minute):

    python tools/people/pack_people.py tools/people Assets/GodOfAccidents/Resources/People/people.bytes

`tools/art/feelings.py` draws the sheet of pictures over villagers' heads, and `tools/art/make_font.py` turns the variable
Fredoka web font into the one bold file the interface uses.
