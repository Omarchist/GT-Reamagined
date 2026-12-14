"""Car specification: every car is a dict of overrides on top of DEFAULTS.

Units are metres. The generator works in a car frame where
  x = right, y = forward, z = up, origin on the ground midway between the axles.
Positions along the car are given relative to an axle so the same numbers work
for different wheelbases:
  *_dy values ending in "f" are relative to the FRONT axle, ending in "r" to the REAR axle.
(The exporter rotates the finished car so it faces -Y in Blender / +Z in Unity.)
"""

DEFAULTS = dict(
    # ---- identity ----
    id="car",
    make="Make",
    model="Model",
    year=1997,
    klass="Sports coupe",
    drive="FR",
    notes="",

    # ---- package ----
    length=4.40,
    width=1.76,
    height=1.29,
    wheelbase=2.50,
    front_overhang=0.92,
    wheel_r=0.315,           # tyre outer radius
    rim_frac=0.64,           # rim radius / tyre radius
    tyre_w=(0.215, 0.225),   # front, rear
    track=(1.48, 1.47),      # wheel centre to wheel centre, front/rear
    wheel_inset=0.015,       # how far the tyre face sits inside the body side
    arch_gap=0.045,          # radial gap tyre -> arch
    arch_segments=8,
    floor_z=0.14,
    sill_z=0.24,
    low_crease_z=0.40,

    # ---- plan view ----
    nose_tip_w=0.80,         # half width at the nose tip, fraction of half width
    nose_round=0.55,         # length over which the nose corners round off
    nose_round_pow=2.0,
    tail_tip_w=0.90,
    tail_round=0.40,
    tail_round_pow=2.0,
    flare_f=0.0,             # extra half width over the front wheels
    flare_r=0.0,
    waist=0.0,               # coke-bottle pinch at the doors
    tuck=0.05,               # how far the sill tucks under
    side_tumble=0.012,       # belt sits this much inboard of the widest point
    rocker_in=0.012,         # rocker crease inset from the widest point
    mid_frac=0.45,           # height of the widest point between rocker and belt
    top_pow=3.0,             # hood/deck crown shape (higher = flatter centre)
    nose_step=0.14,          # max station spacing in the overhangs
    tail_step=0.16,
    smooth_angle=24.0,       # edges sharper than this stay faceted
    sh_round=0.035,          # shoulder rounding (x)
    sh_h=0.025,              # shoulder rounding (z)
    gb_in=0.085,             # side glass base inset from body side
    pillar_w=0.07,           # A/C pillar width at the base

    # ---- front end ----
    lip_z=0.17,
    bumper_mid_z=0.33,
    bumper_top_z=0.50,
    chin_back=0.05,
    nose_setback=0.16,       # hood front edge behind the nose tip
    hood_front_z=0.64,
    hood_crown=0.03,         # extra height of the hood centre over its edges

    # ---- rear end ----
    tail_lip_z=0.30,
    tail_mid_z=0.45,
    tail_btop_z=0.58,
    tail_chin_back=0.04,
    tail_setback=0.05,
    tail_top_z=0.92,         # deck height at the tail edge

    # ---- belt line (top of the body side) ----
    belt_front=0.62,         # at the hood front edge
    belt_fw=0.70,            # over the front wheel
    belt_cowl=0.78,          # at the A-pillar base
    belt_rw=0.82,            # over the rear wheel
    belt_tail=0.84,          # at the tail edge
    fender_peak_f=0.0,       # local rise of the belt over the wheels
    fender_peak_r=0.0,

    # ---- hood / cowl / greenhouse ----
    cowl_dyf=-0.55,          # A-pillar base, from front axle
    cowl_z=0.84,             # hood centre height at the cowl
    hood_bulge=0.0,          # power bulge height (centre)
    ws_sweep=0.10,           # windshield base: centre ahead of corners
    header_dyf=-1.45,        # windshield top (centre), from front axle
    header_sweep=0.05,       # windshield top: corners behind centre
    roof_z=None,             # default = height
    roof_peak_dyf=None,      # where the roof is highest (default: just behind header)
    roof_front_drop=0.015,
    roof_rear_drop=0.04,
    roof_rear_dyr=0.70,      # top of the rear window (centre), from rear axle
    rr_sweep=0.0,
    deck_dyr=-0.15,          # base of the rear window (centre), from rear axle
    deck_sweep=0.08,         # rear window base: corners ahead of centre
    deck_z=0.93,             # deck height at the base of the rear window
    roof_hw=(0.60, 0.57),    # roof half width at rail: front, rear
    rail_drop=0.06,          # side glass top below the roof centre
    roof_crown=0.03,
    extra_roof_rows=(),      # extra roof stations (from front axle)
    rear_style="notch",      # notch | fast | hatch | wagon

    # ---- side glass / pillars ----
    dlo_rear_dyr=(0.50, 0.75),   # side glass rear edge at (belt, roof rail), from rear axle
    dlo_rear_round=0.08,
    bpillar_dyf=None,        # B-pillar centre, from front axle (None = none visible)
    bpillar_w=0.07,
    bpillar_color="black",
    quarter_pillar_dyr=None, # extra pillar splitting a rear quarter window
    pillar_color="body",     # A/C pillars: body | black
    frame_w=0.018,           # black window seal width

    # ---- doors / panels (for panel lines) ----
    doors=2,
    door_front_dyf=-0.42,
    door_rear_dyf=-1.55,
    rear_door_rear_dyr=None,
    fuel_side="right",

    # ---- lights ----
    headlight="rect",        # rect | twin_round | popup | slim | quad_round
    headlight_box=(0.42, 0.78, 0.53, 0.62),   # |x| min, |x| max, z min, z max (front view)
    headlight_slant=0.02,
    indicator="bumper",      # bumper | inboard | outboard | none
    foglights=False,
    taillight="blocks",      # blocks | bar | round | slim
    taillight_box=(0.38, 0.80, 0.70, 0.86),
    grille="slats",          # slats | mesh | none | twin | wide
    grille_box=(0.0, 0.30, 0.42, 0.52),
    intake_box=(0.0, 0.42, 0.22, 0.34),
    plates=True,
    plate_front=True,
    plate_front_z=0.27,
    plate_rear_z=0.55,

    # ---- extras ----
    wing=None,               # dict(h=, chord=, span=, dyr=, uprights=0.5, endplates=False)
    ducktail=0.0,
    hood_scoop=None,         # dict(w=, l=, h=, dyf=)
    hood_vents=False,
    mirrors="door",          # door | race | none
    mirror_dy=0.0,
    exhaust=dict(n=1, side="right", r=0.035, x=0.45),
    roof_rails=False,
    roof_scoop=False,
    side_skirt=0.0,
    side_intake=None,        # dict(y0=, y1= (from rear axle), z0=, z1=) dark intake on the sides
    engine_louvers=False,    # slats on the rear deck (mid-engine)
    soft_top=False,          # roof and pillars in paint2 with a fabric texture
    wipers=True,
    splitter=0.0,

    # ---- wheels ----
    rim_style="5spoke",      # 5spoke | mesh | dish | turbofan | steel | 6spoke | multispoke
    rim_color=(0.75, 0.76, 0.78),
    lug_count=5,
    caliper_color=(0.20, 0.20, 0.22),

    # ---- paint & livery ----
    paint=(0.70, 0.08, 0.06),
    paint2=None,             # lower two-tone / stripe colour
    two_tone=None,           # None | "lower" | "roof"
    stripes=None,            # None | "twin" | "side" | "rally"
    stripe_color=(0.95, 0.95, 0.95),
    bumper_color=None,       # None = body colour
    trim_color=(0.06, 0.06, 0.07),
    race_number=None,
    livery_text=None,
    sun_strip=None,          # text on the windshield banner
    badge_color=(0.80, 0.80, 0.82),
    plate_text="GTR 97",
    tex_size=1024,

    # ---- interior (cockpit): overrides of interior.INTERIOR_DEFAULTS ----
    interior=None,
)


def make_spec(overrides):
    spec = dict(DEFAULTS)
    unknown = set(overrides) - set(DEFAULTS)
    if unknown:
        raise KeyError("Unknown spec keys: %s" % ", ".join(sorted(unknown)))
    spec.update(overrides)
    if spec["roof_z"] is None:
        spec["roof_z"] = spec["height"]
    return spec
