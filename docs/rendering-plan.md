# Rendering plan

Tim's brief of 28 December 2026, kept here so every session works from the same text.
The rules part is also in CLAUDE.md at the repo root.

## What was wrong on 28 December (each point to be checked before fixing)

**Setup**: DeviceQuality didn't know the Space Pro; foveated rendering was off; snapshots skipped
DeviceQuality; Foliage.shader hard-coded a constant around a material float "read as zero".

**Light and sky**: sun at 48 degrees, flat blue sky, flat three-colour ambient (noon in a level
editor); haze and sky colours typed separately in several materials, so distance never matches the sky.

**Ground and rock**: fairways flattened completely, 4 to 6 m ground cells, no roll underfoot; the
ground texture repeats as stripes down the fairways; areas meet in hard, jagged seams (hole3-above);
granite walls are smooth stretched cones, arches look like clay rings, boulders are lumpy spheres, a
thin rock spike stands loose in the hole 6 canyon; tee pads look like untextured boxes.

**Plants**: the ground is a grass picture with a few tufts; conifer sprays so large the trees look
like giant plastic ferns; distant trees are stacked cones; sequoia trunks have lost their fluting.

**Water**: reflections are a fixed blue gradient; pool depth is one value in the middle and one at
the rim (wide white edge, polygon corners, right side of hole9-tee); the big falls are two straight
white ribbons; rainbows are meshes standing in the world, one smeared across a hillside on hole 9.

## The work, in phases

One phase at a time: finish, prove, commit, then stop and show Tim before the next.

**Phase 0, honest baseline.** Fix the four setup points; add the Ultra tier (real device name from
PICO's docs or SDK, else detect a high-end GPU family and log the strings; emulator stays Light).
Snapshots use a chosen tier, fixed seeds (1, 5, 9) and extra views: at your feet, eye level at a
pool edge, up a redwood, toward the sun, away from the sun. A development-only readout and log: CPU
and GPU frame time, draw calls, triangles, memory, world build time. Record the baseline on Quest 2
if one is connected.

**Mixing areas (Tim, 28 Dec 2026).** Redwood forest, granite valley, meadow, red slickrock, slot
canyon, oasis and clear rivers blend into each other with smooth, believable transitions, more
wondrous than real geography. A biome-mix field on the recipe allows single-area courses later.

**Phase 1, the light.** (Changed by Tim on 28 Dec 2026: between golden hour and a bright midday, some
shadows and some sun rays, not too saturated with gold. See `docs/look-refs`.) A clear, fairly high sun,
about 30 to 45 degrees (chosen and tested per seed), nearly white with only a little warmth, a deep blue sky
with white cumulus clouds, natural greens, and soft blue shadow light. Sun rays where light is broken up:
between the redwoods, down the slot canyon, through the rock window. The
walls rise 300 to 460 m: per seed choose a sun direction through an open end or gap, tested against
the height formula so most tees and fairways catch direct light with long raking shadows. Build a
land map at generation (height, sun visibility from the large landforms, sky openness, dampness or
distance to water) that ground, rock, grass, trees and water shaders all read: mountain-scale
shadows beyond real-time range at almost no cost. Crisp, stable real-time shadows near the player,
blending into the land map. One shared sky function for sky, sun glow, clouds, haze, ambient and
reflections; layered haze to the far ranges; clouds lit from the sun side. One shared tone-mapping
function for all landscape shaders, with fine dithering so the sky doesn't band.

**Phase 2, ground and rock.** Finer ground near the holes, coarser far away, no cracks or visible
switching; gentle roll on fairways, tees and baskets level. Break up texture repetition; blend
areas over natural distances with noise and height; pebbles, twigs, leaf litter, small dips where
players stand. One rock generator for hero rocks (code-sculpted, e.g. a distance field meshed by
Burst jobs) with layers, cracks, undercuts, weathering, scree and shaded hollows: boulders, arches,
windows, hoodoos, swirled slickrock. Granite walls as real cliffs: sheer slabs, exfoliation layers,
vertical cracks, ledges with trees, water streaks, broken skylines. Rock sits in the ground: buried
bases, soil and grass around, moss on damp shaded sides. Weathered concrete or stone tee pads set
into the ground.

**Phase 3, grass, trees, flowers, wind.** Real GPU-drawn grass blades in patches that follow the
player, reading height, colour and light from the land map; dense close, thinning smoothly into a
matching ground colour; solid blades, not see-through cards; short on fairways, long in the rough,
dry and sun-bleached in the desert, lush near water; backlit blades glowing toward the sun. Grass bends or shortens around a
landed disc. Flowers in drifts (several species), seed heads, ferns under redwoods, reeds at the
water. Conifers with real branching (limb, twig, small sprays) and sky gaps; varied age, height,
lean; dead limbs, logs, stumps, saplings. Redwoods with deep bark furrows, flared roots, litter.
Distant trees captured from our own generated trees at load, fading without a pop. One shared wind
driven by the hole wind: gusts travel across the meadow and arrive in trees and audio together.

**Phase 4, water, falls, mist, rainbow.** Depth from the real ground under the water; clear
shallows, natural deepening, wet ground and a thin broken foam line. Reflections from a small
environment capture per pool and river stretch, spread over frames as the player approaches,
combined with the shared sky; stronger at low angles; a long sun glitter path. Flow follows bends,
speeds up in narrows, breaks around rocks; caustics on shallow beds. Falls that leave a lip, split,
cling, break into strands and spray, land in churned water; mist drifts with the wind. Rainbow as
real optics: only opposite the sun, about 42 degrees around the anti-solar point, only in mist,
soft and faint, never painted across hillsides.

**Phase 5, life and finish.** Rare, gentle wildlife (Tim, 28 Dec 2026): a butterfly drifting past,
a flock of birds crossing the sky, a squirrel in a tree, a rabbit popping its head out of a burrow.
All made in code, seed-driven, rare enough to be a small surprise, never in the line of play. Pollen in sunbeams, light
shafts in the redwoods and canyon. Compose each hole: foreground, middle and distant landmark from
every tee, and somewhere worth stopping. Walk the course and fix seams, floating objects,
repetition and dull stretches across seeds 1, 5, 9 and three random ones. Final performance pass on
each tier and a breakdown of what takes space in the APK.

## Proving each phase

See CLAUDE.md ("How work is done"). Then stop and give Tim the before and after pictures, what
changed in a few plain sentences, measured numbers, what still looks fake, and what to do next.
