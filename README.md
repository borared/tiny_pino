# Tiny Little Pino

Tiny Little Pino is a 3D puzzle platformer made in Unity by **Team Zinko** for the CADT Game Development final project. You play as Pino, a tiny plush toy trying to escape an oversized house. Solve physical obstacles in the kitchen to reach the bedroom, then find the hidden way out of the bedroom to win.

- **Genre:** 3D puzzle platformer
- **Target audience:** Casual PC players and fans of physics puzzle platformers (ages 10+)
- **Story:** Pino is a tiny toy left behind in a normal human house. At his size, kitchen counters feel like cliffs, cardboard boxes become stairs, ropes become climbing routes and a ceiling fan becomes a moving bridge. The story is told through the environment, the level design and what the player does in the world.

## How to play

### Scene 1: The kitchen

- Pick up and stack cardboard boxes to reach higher surfaces.
- Use the switch to turn on the ceiling fan.
- Grab the rope when the prompt appears, climb to the height you need and let go over the next platform.
- Stay near the center of narrow sticks. If you step near the edge or jump, Pino can slip.
- Wait for a fan blade to swing past, jump on, ride it across the gap and leap toward the air vent.

### Scene 2: The bedroom

- Throw the baseball at the light switch to turn on the light.
- Look at the picture on the bed. It shows where the exit is hidden.
- Find the screwdriver, pull the teddy bear aside and unscrew the vent cover to escape.

Checkpoints save your progress. If Pino falls, choose **Try Again** to go back to the last checkpoint. After you win, choose **Play Again** on the win screen to return to the start menu.

### Keyboard and mouse controls

| Input | Action |
| --- | --- |
| W, A, S, D | Move |
| Mouse | Look around |
| Space | Jump |
| F | Pick up or drop an object, use a switch, or grab or let go of a rope |
| E / Q | Climb up / down while holding a rope |
| Tab | Open the objective note for the current goal |
| Esc | Pause or resume. You can also select **Continue** in the pause menu. |

## Play the Windows or macOS build

The latest builds are in this repository's [Builds](Builds) folder.

1. On the [repository page](https://github.com/borared/tiny_pino), select **Code**, then **Download ZIP**.
2. Extract the whole archive.
3. Open the game for your system, then select **Start Game**.
   - **Windows.** Open `Builds/Windows/Tiny Little Pino.exe`. Keep it in the same folder as `Tiny Little Pino_Data` and the other build files.
   - **macOS 12 or later.** Open `Builds/macOS/Tiny Little Pino.app`. It runs on Intel and Apple Silicon Macs. If macOS blocks the app, go to **System Settings > Privacy & Security** and select **Open Anyway**.

There is also a copy of the game on [Google Drive](https://drive.google.com/drive/folders/136_yw8DHv8q6uCOkw6umcm1OxRdEb3Zs?usp=sharing).

## Open the project in Unity

1. Install Unity **6000.3.8f1** through Unity Hub. The editor version is recorded in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt).
2. Clone the repository.

   ```bash
   git clone https://github.com/borared/tiny_pino.git
   ```

3. In Unity Hub, add the cloned `tiny_pino` folder as a project and open it. Wait for Unity to import the assets.
4. In the Project window, open the start scene from `Assets/Scenes`.
5. Press **Play** in the editor, then select **Start Game**.

## Team Zinko: members and roles

The roles below follow the final project proposal.

| Member | Contact | Responsibility |
| :--- | :--- | :--- |
| **Bora Red** | `boraofficial76@gmail.com` | **World building.** Designs and builds the kitchen and bedroom layouts and places the props and obstacles. Also works on `PlayerController`, camera follow (`MouseLook`), SFX, BGM (`BackgroundMusic`) and the objective UI (`ObjectiveNote`). |
| **Syna Sokunketana** | `synasokunketana@gmail.com` | **Character and object physics.** Player movement, pick up, throw and pull (`PlayerPickup`, `PullableToy`), and how objects react when they are carried, thrown or knocked over. |
| **Tep Khengmengkhim** | `khengmengkhim.tep@student.cadt.edu.kh` | **Checkpoint system.** Places checkpoints, saves progress, respawns the player after death (`CheckpointTrigger`, `FallDeath`), and links this to the lose screen and the lighting. |

---

## Credits

### 3D models (poly.pizza)

All 3D models were downloaded from [poly.pizza](https://poly.pizza). The creator and model ID are kept in each imported folder name under [Assets/ThirdParty/Models](Assets/ThirdParty/Models).

| Model | Creator | Source |
| --- | --- | --- |
| my bed | 64 Bit | [poly.pizza/m/aF8zkL7mfb0](https://poly.pizza/m/aF8zkL7mfb0) |
| Nightstand / Bedside Table | Alex Safayan | [poly.pizza/m/dO469Hvi0oY](https://poly.pizza/m/dO469Hvi0oY) |
| Flashlight | Bruno Oliveira | [poly.pizza/m/8t1DZLLvofk](https://poly.pizza/m/8t1DZLLvofk) |
| Chair | CMHT Oculus | [poly.pizza/m/1MFMOaz3zqe](https://poly.pizza/m/1MFMOaz3zqe) |
| Screwdriver | CreativeTrio | [poly.pizza/m/qBFMjkrKzH](https://poly.pizza/m/qBFMjkrKzH) |
| Villager | Damori | [poly.pizza/m/EENwnqYqh4](https://poly.pizza/m/EENwnqYqh4) |
| Toy plane | davis | [poly.pizza/m/RX6ra3i2Gp](https://poly.pizza/m/RX6ra3i2Gp) |
| Kitchen Table | Don Carson | [poly.pizza/m/artB-Ky9rAz](https://poly.pizza/m/artB-Ky9rAz) |
| Flowery Terrarium | Elionardo Feliciano | [poly.pizza/m/3BuTRAtMpv_](https://poly.pizza/m/3BuTRAtMpv_) |
| Picture frame | Gabriel Valdivia | [poly.pizza/m/6FS0HuI4XXz](https://poly.pizza/m/6FS0HuI4XXz) |
| Toy Block | GreatGavino | [poly.pizza/m/RtwMoLvuTl](https://poly.pizza/m/RtwMoLvuTl) |
| Boots | Isa Lousberg | [poly.pizza/m/7XCvej7wZU](https://poly.pizza/m/7XCvej7wZU) |
| Doormat | Isa Lousberg | [poly.pizza/m/M2uWCZdX1Y](https://poly.pizza/m/M2uWCZdX1Y) |
| Oven Glove | Isa Lousberg | [poly.pizza/m/s5rBvPwCsg](https://poly.pizza/m/s5rBvPwCsg) |
| Air Vent | J-Toastie | [poly.pizza/m/PCqBwDkgAz](https://poly.pizza/m/PCqBwDkgAz) |
| Wall Shelf | J-Toastie | [poly.pizza/m/PSlvyjTt1M](https://poly.pizza/m/PSlvyjTt1M) |
| Toy train | Jair Trejo | [poly.pizza/m/2jFwyCzAAaP](https://poly.pizza/m/2jFwyCzAAaP) |
| Etch-a-Sketch | Jarlan Perez | [poly.pizza/m/5qcZ_2UlMJL](https://poly.pizza/m/5qcZ_2UlMJL) |
| Polaroids | Jarlan Perez | [poly.pizza/m/6BgcoF0LL6y](https://poly.pizza/m/6BgcoF0LL6y) |
| Stack of Bowls | Jarlan Perez | [poly.pizza/m/cPsYWVQo0oI](https://poly.pizza/m/cPsYWVQo0oI) |
| Backpack | jeremy | [poly.pizza/m/cJFKpOZzl8s](https://poly.pizza/m/cJFKpOZzl8s) |
| Monkey | jeremy | [poly.pizza/m/2mYaCEbogPq](https://poly.pizza/m/2mYaCEbogPq) |
| Necktie | jeremy | [poly.pizza/m/5HsEWuyPjik](https://poly.pizza/m/5HsEWuyPjik) |
| Portrait Kit | jeremy | [poly.pizza/m/3YVHXL80L7X](https://poly.pizza/m/3YVHXL80L7X) |
| Standing lamp | jeremy | [poly.pizza/m/7AqWZQIaCQf](https://poly.pizza/m/7AqWZQIaCQf) |
| school desk | Jonathan Granskog | [poly.pizza/m/eP6XIy9ox83](https://poly.pizza/m/eP6XIy9ox83) |
| window | Jonathan Granskog | [poly.pizza/m/9FqbXmzB-CS](https://poly.pizza/m/9FqbXmzB-CS) |
| Rustic Frame / Window | Kavan Bahrami | [poly.pizza/m/4YPmb1PlwT4](https://poly.pizza/m/4YPmb1PlwT4) |
| Bookcase Closed Doors | Kenney | [poly.pizza/m/6Z0Z91EvJw](https://poly.pizza/m/6Z0Z91EvJw) |
| Kitchen Cabinet Drawer | Kenney | [poly.pizza/m/rGZG7vK3fd](https://poly.pizza/m/rGZG7vK3fd) |
| Kitchen Fridge Large | Kenney | [poly.pizza/m/McgsrFB5x6](https://poly.pizza/m/McgsrFB5x6) |
| Kitchen Stove | Kenney | [poly.pizza/m/kTJU2y4R15](https://poly.pizza/m/kTJU2y4R15) |
| Pot Stew | Kenney | [poly.pizza/m/LdMz9bs08D](https://poly.pizza/m/LdMz9bs08D) |
| Toaster | Kenney | [poly.pizza/m/wALulTo6gm](https://poly.pizza/m/wALulTo6gm) |
| Baseball | Poly by Google | [poly.pizza/m/689iUPvWl4y](https://poly.pizza/m/689iUPvWl4y) |
| Blender | Poly by Google | [poly.pizza/m/5on5mJSu0gT](https://poly.pizza/m/5on5mJSu0gT) |
| Bookshelf | Poly by Google | [poly.pizza/m/9NZBndzMCRo](https://poly.pizza/m/9NZBndzMCRo) |
| Boots | Poly by Google | [poly.pizza/m/7HbqG8RwRcA](https://poly.pizza/m/7HbqG8RwRcA) |
| Bouncy castle | Poly by Google | [poly.pizza/m/0oKmmPJ_cD8](https://poly.pizza/m/0oKmmPJ_cD8) |
| Ceiling fan | Poly by Google | [poly.pizza/m/evjKlG1pgr-](https://poly.pizza/m/evjKlG1pgr-) |
| Closet | Poly by Google | [poly.pizza/m/0Cuf7Rv4SfV](https://poly.pizza/m/0Cuf7Rv4SfV) |
| Cups | Poly by Google | [poly.pizza/m/6ou0tofuEfh](https://poly.pizza/m/6ou0tofuEfh) |
| Mule deer | Poly by Google | [poly.pizza/m/e6mV6AYvIrE](https://poly.pizza/m/e6mV6AYvIrE) |
| Parrot | Poly by Google | [poly.pizza/m/dpl7B31PqWX](https://poly.pizza/m/dpl7B31PqWX) |
| Piggy bank | Poly by Google | [poly.pizza/m/dpvS2kdW6I9](https://poly.pizza/m/dpvS2kdW6I9) |
| Rubber Duck | Poly by Google | [poly.pizza/m/9pffFcv7LSm](https://poly.pizza/m/9pffFcv7LSm) |
| Screw | Poly by Google | [poly.pizza/m/1zgZrMcC14_](https://poly.pizza/m/1zgZrMcC14_) |
| Screwdriver | Poly by Google | [poly.pizza/m/4873ED-rB3o](https://poly.pizza/m/4873ED-rB3o) |
| Armabee | Quaternius | [poly.pizza/m/42djT5zJnx](https://poly.pizza/m/42djT5zJnx) |
| Bunk Bed | Quaternius | [poly.pizza/m/XpysaEDXJQ](https://poly.pizza/m/XpysaEDXJQ) |
| Bunny | Quaternius | [poly.pizza/m/irZjWFARyl](https://poly.pizza/m/irZjWFARyl) |
| Cable | Quaternius | [poly.pizza/m/aoNcGMnNiG](https://poly.pizza/m/aoNcGMnNiG) |
| Cardboard Boxes | Quaternius | [poly.pizza/m/rdKKO0DvMG](https://poly.pizza/m/rdKKO0DvMG) |
| Cat | Quaternius | [poly.pizza/m/2f54vbV0In](https://poly.pizza/m/2f54vbV0In) |
| Cobweb | Quaternius | [poly.pizza/m/EHYNWew6JK](https://poly.pizza/m/EHYNWew6JK) |
| Door | Quaternius | [poly.pizza/m/a948jjnuaL](https://poly.pizza/m/a948jjnuaL) |
| Houseplant | Quaternius | [poly.pizza/m/IBLX2Jz90O](https://poly.pizza/m/IBLX2Jz90O) |
| Monkroose | Quaternius | [poly.pizza/m/j4rVPvxyLg](https://poly.pizza/m/j4rVPvxyLg) |
| Spider | Quaternius | [poly.pizza/m/yRYJiAJyiM](https://poly.pizza/m/yRYJiAJyiM) |
| Pillows | Rendercore | [poly.pizza/m/bf3FiSGDzl](https://poly.pizza/m/bf3FiSGDzl) |
| SD Macross VF-1J Posed | Tipatat Chennavasin | [poly.pizza/m/0k83O8kEUL9](https://poly.pizza/m/0k83O8kEUL9) |
| Flower Pot | Zsky | [poly.pizza/m/XOT4ajEFjU](https://poly.pizza/m/XOT4ajEFjU) |
| Hanging Flower Pot | Zsky | [poly.pizza/m/qS7bDdISw7](https://poly.pizza/m/qS7bDdISw7) |
| Sink Kitchen Cabinet | Zsky | [poly.pizza/m/89mMXmsbLN](https://poly.pizza/m/89mMXmsbLN) |

### Bedroom sound effects (Pixabay)

All bedroom sound effects come from [pixabay.com](https://pixabay.com).

| Sound in game | File | Pixabay sound | Creator |
| --- | --- | --- | --- |
| Baseball dropping and bouncing | [`ball_drop.mp3`](Assets/Audio/SFX/ball_drop.mp3) | ball | freesound_community |
| Unscrewing the vent cover | [`unscrew_screw.mp3`](Assets/Audio/SFX/unscrew_screw.mp3) | Tools Screw Clamp | freesound_community |

### References

- Unity scripting references for player movement, physics objects and camera collision: [CharacterController](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/charactercontroller), [Rigidbody](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/rigidbody), [Physics.SphereCast](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/physics/spherecast)
- AI assistance was used to revise this README.

## Project links

| Deliverable | Link |
| --- | --- |
| Source repository | [Tiny Little Pino on GitHub](https://github.com/borared/tiny_pino) |
| Gameplay video | [https://www.youtube.com/watch?v=ap6fAule5g4](https://www.youtube.com/watch?v=ap6fAule5g4) |
| Playable build | [Windows](Builds/Windows), [macOS](Builds/macOS), [Google Drive](https://drive.google.com/drive/folders/136_yw8DHv8q6uCOkw6umcm1OxRdEb3Zs?usp=sharing) |
