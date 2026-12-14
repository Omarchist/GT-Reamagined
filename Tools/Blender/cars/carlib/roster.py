"""The car roster. Every make, model and design here is fictional.

Each entry overrides spec.DEFAULTS. Cars evoke a class of late-80s / 90s car
without copying any real model.
"""

ROSTER = []


def car(**kw):
    ROSTER.append(kw)
    return kw


# ------------------------------------------------------------------ Tetsuda Kaze GT Twin Turbo
# Japanese twin-turbo 2+2 GT, front engine, fastback hatch, integrated wing.
KAZE = car(
    id="tetsuda_kaze_gtt", make="Tetsuda", model="Kaze GT Twin Turbo", year=1994,
    klass="Sports coupe", drive="FR",
    notes="Twin-turbo 3.0 straight six, long hood, fastback glass hatch.",
    length=4.52, width=1.81, height=1.27, wheelbase=2.55, front_overhang=0.97,
    wheel_r=0.325, rim_frac=0.66, tyre_w=(0.235, 0.255), track=(1.53, 1.54),
    sill_z=0.23, low_crease_z=0.38, floor_z=0.13,
    nose_tip_w=0.70, nose_round=0.62, tail_tip_w=0.86, tail_round=0.50,
    lip_z=0.16, bumper_mid_z=0.29, bumper_top_z=0.45, chin_back=0.07, nose_setback=0.26,
    hood_front_z=0.60, hood_crown=0.03,
    tail_lip_z=0.30, tail_mid_z=0.44, tail_btop_z=0.58, tail_setback=0.06, tail_top_z=0.97,
    belt_front=0.60, belt_fw=0.71, belt_cowl=0.76, belt_rw=0.82, belt_tail=0.86,
    cowl_dyf=-0.62, cowl_z=0.83, ws_sweep=0.12,
    header_dyf=-1.50, header_sweep=0.06, roof_peak_dyf=-1.75,
    roof_rear_dyr=0.62, deck_dyr=-0.58, deck_sweep=0.10, deck_z=0.95,
    roof_hw=(0.58, 0.55), rail_drop=0.055, rear_style="fast",
    dlo_rear_dyr=(0.18, 0.55), frame_w=0.016,
    door_front_dyf=-0.46, door_rear_dyf=-1.70,
    headlight="rect", headlight_box=(0.40, 0.80, 0.47, 0.55), headlight_slant=0.03,
    indicator="bumper", grille="none",
    intake_box=(0.0, 0.44, 0.19, 0.32),
    taillight="round", taillight_box=(0.50, 0.84, 0.70, 0.86),
    wing=dict(h=0.10, chord=0.24, span=1.46, dyr=-0.82, angle=7, uprights=0.60),
    exhaust=dict(n=2, side="both", r=0.042, x=0.56),
    rim_style="5spoke", rim_color=(0.80, 0.81, 0.83),
    paint=(0.66, 0.04, 0.04), plate_text="TK 594",
    interior=dict(
        rhd=True, layout="twin", tach_left=False, speedo_max=300, tach_max=8, redline=6800,
        small_gauges=("boost", "temp"), needle=(0.98, 0.30, 0.10),
        seat=(0.07, 0.07, 0.08), seat_insert=(0.12, 0.12, 0.13), seat_pattern="stripes",
        seat_accent=(0.62, 0.08, 0.06), rear_seats=True, wheel_r=0.18,
    ),
)

# ------------------------------------------------------------------ Tetsuda Kaze RC
# The same car built for GT racing: wide body, splitter, big wing, race livery.
KAZE_RC = car(
    **{k: v for k, v in KAZE.items() if k not in (
        "id", "model", "klass", "notes", "width", "track", "wing", "paint", "plate_text",
        "rim_style", "rim_color", "lip_z", "sill_z", "exhaust", "tyre_w", "interior")},
    id="tetsuda_kaze_rc", model="Kaze RC", klass="GT race car",
    notes="Factory GT racer: flared arches, splitter, high wing, race livery.",
    width=1.95, track=(1.62, 1.64), flare_f=0.06, flare_r=0.08, tyre_w=(0.28, 0.31),
    lip_z=0.10, sill_z=0.20, side_skirt=0.04, splitter=0.05,
    wing=dict(h=0.24, chord=0.30, span=1.72, dyr=-0.86, angle=11, uprights=0.40, endplates=True,
              color="black"),
    exhaust=dict(n=1, side="right", r=0.05, x=0.70),
    mirrors="race", plates=False, pillar_color="black",
    rim_style="mesh", rim_color=(0.78, 0.64, 0.26),
    paint=(0.93, 0.93, 0.91), paint2=(0.06, 0.16, 0.52), stripes="race",
    stripe_color=(0.80, 0.07, 0.08), race_number=23, sun_strip="TETSUDA",
    livery_text="KAZE", plate_text="",
    interior=dict(
        rhd=True, layout="race", speedo_max=320, speedo_step=40, tach_max=10, redline=8200,
        small_gauges=("oil", "temp"), needle=(1.0, 0.88, 0.15), dial_accent=(0.95, 0.20, 0.10),
        dash=(0.07, 0.07, 0.075), dash2=(0.06, 0.06, 0.065), seat=(0.06, 0.06, 0.07),
        seat_insert=(0.09, 0.09, 0.10), seat_pattern="race", seat_accent=(0.80, 0.08, 0.06),
        seat_type="bucket", passenger_seat=False, rear_seats=False, stripped=True, radio=False,
        cage=(0.06, 0.16, 0.52), extinguisher=True, shift_light=True,
        wheel_r=0.165, wheel_rim=(0.19, 0.19, 0.20), wheel_mark=(0.98, 0.85, 0.10), steer_ratio=11.0,
    ),
)

# ------------------------------------------------------------------ Hoshiro Raiden RS
# Compact four-door rally homologation special: AWD, hood scoop, tall wing.
car(
    id="hoshiro_raiden_rs", make="Hoshiro", model="Raiden RS", year=1996,
    klass="Sports sedan", drive="4WD",
    notes="2.0 turbo flat four, all-wheel drive, homologation sedan.",
    length=4.35, width=1.70, height=1.42, wheelbase=2.52, front_overhang=0.88,
    wheel_r=0.31, rim_frac=0.66, tyre_w=(0.205, 0.205), track=(1.47, 1.46),
    sill_z=0.26, low_crease_z=0.42, floor_z=0.15,
    nose_tip_w=0.80, nose_round=0.50, tail_tip_w=0.88, tail_round=0.42,
    lip_z=0.19, bumper_mid_z=0.33, bumper_top_z=0.50, chin_back=0.05, nose_setback=0.12,
    hood_front_z=0.66,
    tail_lip_z=0.32, tail_mid_z=0.46, tail_btop_z=0.62, tail_setback=0.05, tail_top_z=1.00,
    belt_front=0.65, belt_fw=0.74, belt_cowl=0.83, belt_rw=0.88, belt_tail=0.91,
    cowl_dyf=-0.72, cowl_z=0.88, ws_sweep=0.10,
    header_dyf=-1.36, header_sweep=0.05,
    roof_rear_dyr=0.30, deck_dyr=-0.22, deck_sweep=0.08, deck_z=0.98,
    roof_hw=(0.57, 0.56), rail_drop=0.06, rear_style="notch",
    doors=4, door_front_dyf=-0.42, door_rear_dyf=-1.50, rear_door_rear_dyr=0.32,
    bpillar_dyf=-1.53, bpillar_w=0.07, dlo_rear_dyr=(0.18, 0.36),
    headlight="rect", headlight_box=(0.38, 0.76, 0.52, 0.62), headlight_slant=0.015,
    indicator="outboard", grille="mesh", grille_box=(0.0, 0.30, 0.53, 0.61),
    intake_box=(0.0, 0.52, 0.22, 0.38), foglights=True,
    taillight="blocks", taillight_box=(0.42, 0.80, 0.78, 0.91),
    wing=dict(h=0.17, chord=0.22, span=1.34, dyr=-0.74, angle=10, uprights=0.70),
    hood_scoop=dict(w=0.50, l=0.42, h=0.065, dyf=-0.34),
    exhaust=dict(n=1, side="right", r=0.05, x=0.42),
    rim_style="6spoke", rim_color=(0.80, 0.66, 0.30),
    paint=(0.07, 0.18, 0.52), plate_text="HR 296",
    interior=dict(
        rhd=True, layout="twin", speedo_max=280, tach_max=9, redline=7600,
        small_gauges=("boost", "temp"), needle=(0.98, 0.18, 0.10),
        seat=(0.07, 0.07, 0.09), seat_insert=(0.10, 0.15, 0.36), seat_pattern="check",
        rear_seats=True, steer_ratio=14.0,
    ),
)

# ------------------------------------------------------------------ Peyrac Vif 1.9
# French three-door hot hatch with dark lower body and a red pinstripe.
car(
    id="peyrac_vif_19", make="Peyrac", model="Vif 1.9", year=1989,
    klass="Hot hatch", drive="FF",
    notes="1.9 16-valve four, front-wheel drive, featherweight.",
    length=3.72, width=1.62, height=1.36, wheelbase=2.42, front_overhang=0.70,
    wheel_r=0.285, rim_frac=0.62, tyre_w=(0.185, 0.185), track=(1.40, 1.38),
    sill_z=0.25, low_crease_z=0.40, floor_z=0.15,
    nose_tip_w=0.86, nose_round=0.40, tail_tip_w=0.92, tail_round=0.30,
    lip_z=0.20, bumper_mid_z=0.31, bumper_top_z=0.47, chin_back=0.03, nose_setback=0.09,
    hood_front_z=0.66,
    tail_lip_z=0.29, tail_mid_z=0.40, tail_btop_z=0.53, tail_setback=0.04, tail_top_z=0.90,
    belt_front=0.66, belt_fw=0.71, belt_cowl=0.82, belt_rw=0.86, belt_tail=0.88,
    cowl_dyf=-0.36, cowl_z=0.85, ws_sweep=0.08,
    header_dyf=-1.12, header_sweep=0.05,
    roof_rear_dyr=-0.24, deck_dyr=-0.54, deck_sweep=0.03, deck_z=0.90,
    roof_hw=(0.57, 0.56), rail_drop=0.05, rear_style="hatch",
    dlo_rear_dyr=(-0.32, -0.20), quarter_pillar_dyr=0.28,
    door_front_dyf=-0.40, door_rear_dyf=-1.62,
    headlight="rect", headlight_box=(0.30, 0.71, 0.54, 0.64), headlight_slant=0.0,
    indicator="outboard", grille="slats", grille_box=(0.0, 0.28, 0.55, 0.63),
    intake_box=(0.0, 0.30, 0.22, 0.30),
    taillight="blocks", taillight_box=(0.40, 0.74, 0.58, 0.76),
    exhaust=dict(n=1, side="right", r=0.03, x=0.40),
    two_tone="lower", paint2=(0.18, 0.18, 0.20), stripe_color=(0.80, 0.08, 0.08),
    bumper_color=(0.18, 0.18, 0.20),
    rim_style="dish", rim_color=(0.86, 0.87, 0.88), lug_count=4,
    paint=(0.92, 0.92, 0.89), plate_text="389 PV 75",
    interior=dict(
        rhd=False, layout="twin", speedo_max=240, tach_max=8, redline=6900,
        small_gauges=("temp", "fuel"), dial_face=(0.90, 0.90, 0.86), dial_mark=(0.06, 0.06, 0.07),
        needle=(0.90, 0.14, 0.08), seat=(0.15, 0.15, 0.17), seat_insert=(0.30, 0.30, 0.32),
        seat_pattern="stripes", seat_accent=(0.80, 0.10, 0.08), rear_seats=True, wheel_r=0.18,
    ),
)

# ------------------------------------------------------------------ Ostwerk Falke 3.0 SR
# German four-door sports saloon: upright glasshouse, wide horizontal grille.
car(
    id="ostwerk_falke_30sr", make="Ostwerk", model="Falke 3.0 SR", year=1992,
    klass="Sports sedan", drive="FR",
    notes="3.0 straight six, rear-wheel drive, autobahn cruiser.",
    length=4.50, width=1.72, height=1.39, wheelbase=2.70, front_overhang=0.78,
    wheel_r=0.31, rim_frac=0.64, tyre_w=(0.225, 0.245), track=(1.46, 1.48),
    sill_z=0.26, low_crease_z=0.43, floor_z=0.15,
    nose_tip_w=0.84, nose_round=0.42, tail_tip_w=0.90, tail_round=0.36,
    lip_z=0.20, bumper_mid_z=0.34, bumper_top_z=0.52, chin_back=0.04, nose_setback=0.09,
    hood_front_z=0.70,
    tail_lip_z=0.33, tail_mid_z=0.47, tail_btop_z=0.62, tail_setback=0.04, tail_top_z=1.00,
    belt_front=0.69, belt_fw=0.76, belt_cowl=0.85, belt_rw=0.90, belt_tail=0.94,
    cowl_dyf=-0.70, cowl_z=0.91, ws_sweep=0.09,
    header_dyf=-1.32, header_sweep=0.05,
    roof_rear_dyr=0.40, deck_dyr=-0.14, deck_sweep=0.07, deck_z=0.99,
    roof_hw=(0.58, 0.57), rail_drop=0.055, rear_style="notch",
    doors=4, door_front_dyf=-0.40, door_rear_dyf=-1.48, rear_door_rear_dyr=0.36,
    bpillar_dyf=-1.51, dlo_rear_dyr=(0.20, 0.45),
    headlight="rect", headlight_box=(0.30, 0.76, 0.56, 0.66), headlight_slant=0.0,
    indicator="outboard", grille="wide", grille_box=(0.0, 0.27, 0.57, 0.66),
    intake_box=(0.0, 0.48, 0.24, 0.32),
    taillight="blocks", taillight_box=(0.34, 0.82, 0.74, 0.90),
    exhaust=dict(n=2, side="right", r=0.035, x=0.45),
    rim_style="multispoke", rim_color=(0.78, 0.79, 0.81),
    paint=(0.58, 0.60, 0.62), plate_text="OS 3019",
    interior=dict(
        rhd=False, layout="quad", speedo_max=280, tach_max=8, redline=7300,
        small_gauges=("temp", "oil", "fuel", "volt"), needle=(0.98, 0.45, 0.10),
        seat=(0.18, 0.18, 0.19), seat_insert=(0.24, 0.24, 0.25), seat_pattern="pleats",
        wood=(0.34, 0.17, 0.07), wheel_spokes=4, rear_seats=True, headliner=(0.62, 0.61, 0.58),
    ),
)

# ------------------------------------------------------------------ Granville Rampart V8
# American V8 fastback: long hood with a power dome, quad round lamps, stripes.
car(
    id="granville_rampart_v8", make="Granville", model="Rampart V8", year=1993,
    klass="Muscle coupe", drive="FR",
    notes="5.7 V8, rear-wheel drive, long hood, short deck.",
    length=4.86, width=1.88, height=1.31, wheelbase=2.62, front_overhang=1.02,
    wheel_r=0.33, rim_frac=0.64, tyre_w=(0.245, 0.275), track=(1.56, 1.57),
    sill_z=0.25, low_crease_z=0.41, floor_z=0.14,
    nose_tip_w=0.72, nose_round=0.62, tail_tip_w=0.90, tail_round=0.45,
    lip_z=0.18, bumper_mid_z=0.32, bumper_top_z=0.49, chin_back=0.06, nose_setback=0.20,
    hood_front_z=0.66, hood_bulge=0.05,
    tail_lip_z=0.32, tail_mid_z=0.46, tail_btop_z=0.62, tail_setback=0.05, tail_top_z=0.99,
    belt_front=0.64, belt_fw=0.74, belt_cowl=0.81, belt_rw=0.86, belt_tail=0.89,
    cowl_dyf=-0.82, cowl_z=0.90, ws_sweep=0.12,
    header_dyf=-1.64, header_sweep=0.06,
    roof_rear_dyr=0.42, deck_dyr=-0.62, deck_sweep=0.10, deck_z=0.97,
    roof_hw=(0.60, 0.58), rail_drop=0.055, rear_style="fast",
    dlo_rear_dyr=(0.30, 0.48),
    door_front_dyf=-0.50, door_rear_dyf=-1.78,
    headlight="twin_round", headlight_box=(0.40, 0.80, 0.505, 0.605),
    indicator="bumper", grille="mesh", grille_box=(0.0, 0.34, 0.51, 0.60),
    intake_box=(0.0, 0.46, 0.21, 0.31),
    taillight="bar", taillight_box=(0.34, 0.86, 0.72, 0.86),
    wing=dict(h=0.07, chord=0.20, span=1.50, dyr=-0.95, angle=4, uprights=0.75),
    exhaust=dict(n=2, side="both", r=0.045, x=0.62),
    stripes="twin", stripe_color=(0.94, 0.94, 0.92),
    rim_style="5spoke", rim_color=(0.36, 0.37, 0.39),
    paint=(0.05, 0.09, 0.30), plate_text="RMP 893",
    interior=dict(
        rhd=False, layout="quad", speedo_max=280, tach_max=7, redline=5800,
        small_gauges=("oil", "temp", "volt", "fuel"), needle=(0.95, 0.20, 0.10),
        dash=(0.10, 0.11, 0.14), dash2=(0.09, 0.10, 0.13), trim=(0.13, 0.14, 0.18),
        seat=(0.12, 0.13, 0.17), seat_insert=(0.16, 0.17, 0.23), seat_pattern="pleats",
        seat_type="comfort", wheel_spokes=4, wheel_r=0.19, steer_ratio=16.0, rear_seats=True,
    ),
)

# ------------------------------------------------------------------ Velloro Aurea V12
# Italian mid-engine wedge: pop-up lamps, side intakes, louvred engine deck.
AUREA = car(
    id="velloro_aurea_v12", make="Velloro", model="Aurea V12", year=1995,
    klass="Supercar", drive="MR",
    notes="Mid-mounted 5.7 V12, rear-wheel drive, cab-forward wedge.",
    length=4.46, width=2.00, height=1.12, wheelbase=2.65, front_overhang=1.04,
    wheel_r=0.33, rim_frac=0.68, tyre_w=(0.245, 0.335), track=(1.60, 1.64),
    sill_z=0.20, low_crease_z=0.36, floor_z=0.11, flare_r=0.03,
    nose_tip_w=0.66, nose_round=0.80, nose_round_pow=1.6, tail_tip_w=0.92, tail_round=0.32,
    lip_z=0.14, bumper_mid_z=0.25, bumper_top_z=0.40, chin_back=0.06, nose_setback=0.12,
    hood_front_z=0.50, hood_crown=0.02,
    tail_lip_z=0.30, tail_mid_z=0.46, tail_btop_z=0.62, tail_setback=0.04, tail_top_z=0.96,
    belt_front=0.49, belt_fw=0.66, belt_cowl=0.71, belt_rw=0.86, belt_tail=0.92,
    fender_peak_f=0.04, fender_peak_r=0.02,
    cowl_dyf=-0.05, cowl_z=0.76, ws_sweep=0.14,
    header_dyf=-1.02, header_sweep=0.08, roof_peak_dyf=-1.30,
    roof_rear_dyr=0.95, deck_dyr=0.18, deck_sweep=0.12, deck_z=0.93,
    roof_hw=(0.58, 0.55), rail_drop=0.05, rear_style="fast",
    gb_in=0.10, side_tumble=0.02, pillar_color="black",
    dlo_rear_dyr=(0.88, 1.02),
    door_front_dyf=-0.22, door_rear_dyf=-1.45,
    side_intake=dict(y0=0.42, y1=1.02, z0=0.40, z1=0.74),
    engine_louvers=True,
    headlight="popup", headlight_box=(0.50, 0.80, 0.40, 0.45),
    indicator="bumper", grille="none",
    intake_box=(0.0, 0.58, 0.17, 0.30),
    taillight="bar", taillight_box=(0.30, 0.92, 0.70, 0.82),
    wing=dict(h=0.13, chord=0.24, span=1.62, dyr=-0.52, angle=6, uprights=0.55),
    exhaust=dict(n=4, side="both", r=0.038, x=0.30),
    rim_style="5spoke", rim_color=(0.82, 0.83, 0.85),
    paint=(0.95, 0.70, 0.04), plate_text="VA 1295",
    interior=dict(
        rhd=False, layout="race", speedo_max=360, speedo_step=40, tach_max=10, redline=7800,
        small_gauges=("oil", "temp"), needle=(0.98, 0.42, 0.10),
        dash=(0.07, 0.07, 0.07), dash2=(0.08, 0.08, 0.08), trim=(0.50, 0.36, 0.22),
        seat=(0.55, 0.39, 0.23), seat_insert=(0.62, 0.45, 0.28), seat_pattern="pleats",
        rear_seats=False, wheel_r=0.175, seat_h=0.18, headroom=0.10, headliner=(0.12, 0.12, 0.12),
    ),
)

# ------------------------------------------------------------------ Ashcombe Kestrel
# British two-seat roadster with its soft top up.
car(
    id="ashcombe_kestrel", make="Ashcombe", model="Kestrel 1.8", year=1991,
    klass="Roadster", drive="FR",
    notes="1.8 twin-cam four, rear-wheel drive, folding soft top.",
    length=3.96, width=1.68, height=1.24, wheelbase=2.27, front_overhang=0.80,
    wheel_r=0.295, rim_frac=0.64, tyre_w=(0.195, 0.195), track=(1.42, 1.43),
    sill_z=0.24, low_crease_z=0.38, floor_z=0.14,
    nose_tip_w=0.66, nose_round=0.62, tail_tip_w=0.84, tail_round=0.42,
    lip_z=0.20, bumper_mid_z=0.30, bumper_top_z=0.44, chin_back=0.05, nose_setback=0.22,
    hood_front_z=0.58,
    tail_lip_z=0.32, tail_mid_z=0.44, tail_btop_z=0.58, tail_setback=0.05, tail_top_z=0.86,
    belt_front=0.58, belt_fw=0.68, belt_cowl=0.78, belt_rw=0.82, belt_tail=0.84,
    cowl_dyf=-0.60, cowl_z=0.82, ws_sweep=0.07,
    header_dyf=-1.02, header_sweep=0.04,
    roof_rear_dyr=0.62, deck_dyr=0.12, deck_sweep=0.06, deck_z=0.86,
    roof_hw=(0.56, 0.54), rail_drop=0.04, rear_style="notch", roof_crown=0.02,
    dlo_rear_dyr=(0.86, 0.90),
    soft_top=True, paint2=(0.07, 0.07, 0.08), pillar_color="body",
    door_front_dyf=-0.52, door_rear_dyf=-1.48,
    headlight="single_round", headlight_box=(0.52, 0.70, 0.455, 0.555),
    indicator="bumper", grille="mesh", grille_box=(0.0, 0.20, 0.28, 0.40),
    intake_box=(0.0, 0.0, 0.0, 0.0),
    taillight="round", taillight_box=(0.52, 0.76, 0.64, 0.74),
    exhaust=dict(n=2, side="right", r=0.03, x=0.42),
    rim_style="multispoke", rim_color=(0.80, 0.81, 0.83), lug_count=4,
    paint=(0.05, 0.22, 0.12), plate_text="K21 ASH",
    interior=dict(
        rhd=True, layout="twin", speedo_max=240, tach_max=8, redline=7200,
        small_gauges=("temp", "fuel"), dial_face=(0.90, 0.86, 0.72), dial_mark=(0.06, 0.06, 0.06),
        needle=(0.08, 0.08, 0.08), seat=(0.50, 0.34, 0.20), seat_insert=(0.58, 0.41, 0.25),
        seat_pattern="pleats", wood=(0.36, 0.18, 0.07), wheel_rim=(0.38, 0.20, 0.08),
        wheel_spoke=(0.66, 0.66, 0.68), rear_seats=False, headliner=(0.08, 0.08, 0.09), wheel_r=0.18,
    ),
)

# ------------------------------------------------------------------ Arklund Fjell Turbo
# Swedish five-door estate: boxy, roof rails, turbo.
car(
    id="arklund_fjell_turbo", make="Arklund", model="Fjell Turbo", year=1993,
    klass="Estate", drive="FR",
    notes="2.3 turbo four, rear-wheel drive, the fastest way to move a sofa.",
    length=4.79, width=1.76, height=1.44, wheelbase=2.77, front_overhang=0.90,
    wheel_r=0.305, rim_frac=0.64, tyre_w=(0.205, 0.205), track=(1.48, 1.48),
    sill_z=0.27, low_crease_z=0.44, floor_z=0.16,
    nose_tip_w=0.88, nose_round=0.34, tail_tip_w=0.95, tail_round=0.22,
    lip_z=0.22, bumper_mid_z=0.36, bumper_top_z=0.54, chin_back=0.03, nose_setback=0.08,
    hood_front_z=0.72,
    tail_lip_z=0.31, tail_mid_z=0.44, tail_btop_z=0.58, tail_setback=0.04, tail_top_z=0.88,
    belt_front=0.71, belt_fw=0.77, belt_cowl=0.86, belt_rw=0.88, belt_tail=0.89,
    cowl_dyf=-0.74, cowl_z=0.92, ws_sweep=0.08,
    header_dyf=-1.38, header_sweep=0.04,
    roof_rear_dyr=-0.92, deck_dyr=-1.07, deck_sweep=0.02, deck_z=0.88, rr_sweep=0.02,
    roof_front_drop=0.01, roof_rear_drop=0.015, roof_peak_dyf=-2.0,
    roof_hw=(0.59, 0.59), rail_drop=0.06, rear_style="wagon", roof_rails=True,
    doors=4, door_front_dyf=-0.42, door_rear_dyf=-1.50, rear_door_rear_dyr=0.32,
    bpillar_dyf=-1.53, quarter_pillar_dyr=0.30, dlo_rear_dyr=(-0.96, -0.90),
    headlight="rect", headlight_box=(0.28, 0.76, 0.57, 0.69), headlight_slant=0.0,
    indicator="outboard", grille="slats", grille_box=(0.0, 0.26, 0.57, 0.69),
    intake_box=(0.0, 0.44, 0.25, 0.33),
    taillight="blocks", taillight_box=(0.38, 0.84, 0.64, 0.84),
    exhaust=dict(n=1, side="right", r=0.035, x=0.45),
    rim_style="dish", rim_color=(0.78, 0.79, 0.80),
    paint=(0.36, 0.05, 0.06), plate_text="ARK 293",
    interior=dict(
        rhd=False, layout="quad", speedo_max=260, tach_max=7, redline=6300,
        small_gauges=("boost", "temp", "fuel", "oil"), needle=(0.98, 0.32, 0.10),
        seat=(0.22, 0.22, 0.23), seat_insert=(0.30, 0.30, 0.31), seat_pattern="stripes",
        seat_accent=(0.40, 0.40, 0.42), seat_type="comfort", wheel_spokes=4, wheel_r=0.19,
        steer_ratio=16.0, rear_seats=True,
    ),
)

# ------------------------------------------------------------------ Hoshiro Pico 1.3
# Small Japanese city hatch: the starter car.
car(
    id="hoshiro_pico_13", make="Hoshiro", model="Pico 1.3", year=1990,
    klass="City car", drive="FF",
    notes="1.3 four, front-wheel drive, steel wheels, honest fun.",
    length=3.62, width=1.60, height=1.42, wheelbase=2.34, front_overhang=0.66,
    wheel_r=0.275, rim_frac=0.60, tyre_w=(0.165, 0.165), track=(1.38, 1.36),
    sill_z=0.26, low_crease_z=0.42, floor_z=0.16,
    nose_tip_w=0.84, nose_round=0.40, tail_tip_w=0.94, tail_round=0.26,
    lip_z=0.22, bumper_mid_z=0.33, bumper_top_z=0.48, chin_back=0.03, nose_setback=0.13,
    hood_front_z=0.70,
    tail_lip_z=0.30, tail_mid_z=0.41, tail_btop_z=0.54, tail_setback=0.04, tail_top_z=0.90,
    belt_front=0.70, belt_fw=0.76, belt_cowl=0.86, belt_rw=0.88, belt_tail=0.90,
    cowl_dyf=-0.30, cowl_z=0.90, ws_sweep=0.07,
    header_dyf=-0.95, header_sweep=0.04,
    roof_rear_dyr=-0.30, deck_dyr=-0.54, deck_sweep=0.03, deck_z=0.90,
    roof_hw=(0.57, 0.56), rail_drop=0.05, rear_style="hatch",
    dlo_rear_dyr=(-0.18, -0.10),
    door_front_dyf=-0.36, door_rear_dyf=-1.52,
    headlight="rect", headlight_box=(0.36, 0.70, 0.57, 0.67), headlight_slant=0.01,
    indicator="outboard", grille="slats", grille_box=(0.0, 0.29, 0.58, 0.65),
    intake_box=(0.0, 0.36, 0.25, 0.31),
    taillight="blocks", taillight_box=(0.50, 0.76, 0.58, 0.82),
    bumper_color=(0.15, 0.15, 0.16),
    exhaust=dict(n=1, side="right", r=0.028, x=0.38),
    rim_style="steel", rim_color=(0.60, 0.61, 0.63), lug_count=4,
    paint=(0.45, 0.66, 0.82), plate_text="HP 1300",
    interior=dict(
        rhd=True, layout="centre", speedo_max=200, tach_max=8, redline=6800,
        small_gauges=("fuel",), needle=(0.98, 0.45, 0.10),
        dash=(0.22, 0.22, 0.23), dash2=(0.19, 0.19, 0.20), trim=(0.28, 0.28, 0.29), console=(0.20, 0.20, 0.21),
        seat=(0.14, 0.15, 0.20), seat_insert=(0.18, 0.20, 0.28), seat_pattern="confetti",
        seat_type="comfort", wheel_spokes=2, wheel_r=0.185, steer_ratio=18.0, rear_seats=True,
    ),
)


# ------------------------------------------------------------------ Moriya Tsubame MR-T
# Small Japanese mid-engine two-seater: pop-up lamps, side scoops, flat engine deck.
car(
    id="moriya_tsubame_mrt", make="Moriya", model="Tsubame MR-T", year=1991,
    klass="Sports coupe", drive="MR",
    notes="Mid-mounted 2.0 turbo four, rear-wheel drive, light and twitchy.",
    length=4.17, width=1.70, height=1.235, wheelbase=2.40, front_overhang=0.92,
    wheel_r=0.30, rim_frac=0.64, tyre_w=(0.195, 0.225), track=(1.47, 1.46),
    sill_z=0.22, low_crease_z=0.37, floor_z=0.12,
    nose_tip_w=0.72, nose_round=0.62, nose_round_pow=1.8, tail_tip_w=0.90, tail_round=0.36,
    lip_z=0.16, bumper_mid_z=0.27, bumper_top_z=0.42, chin_back=0.05, nose_setback=0.14,
    hood_front_z=0.55, hood_crown=0.025,
    tail_lip_z=0.30, tail_mid_z=0.45, tail_btop_z=0.60, tail_setback=0.04, tail_top_z=0.92,
    belt_front=0.54, belt_fw=0.67, belt_cowl=0.74, belt_rw=0.86, belt_tail=0.90,
    cowl_dyf=-0.30, cowl_z=0.80, ws_sweep=0.12,
    header_dyf=-1.18, header_sweep=0.06, roof_peak_dyf=-1.40,
    roof_rear_dyr=0.66, deck_dyr=0.06, deck_sweep=0.08, deck_z=0.95,
    roof_hw=(0.56, 0.54), rail_drop=0.05, rear_style="fast",
    gb_in=0.09, pillar_color="black", dlo_rear_dyr=(0.62, 0.72),
    door_front_dyf=-0.26, door_rear_dyf=-1.40,
    side_intake=dict(y0=0.42, y1=0.82, z0=0.44, z1=0.70),
    engine_louvers=True,
    headlight="popup", headlight_box=(0.46, 0.78, 0.43, 0.48),
    indicator="bumper", grille="none",
    intake_box=(0.0, 0.50, 0.19, 0.30),
    taillight="bar", taillight_box=(0.30, 0.86, 0.68, 0.82),
    wing=dict(h=0.08, chord=0.20, span=1.42, dyr=-0.62, angle=5, uprights=0.62),
    exhaust=dict(n=2, side="both", r=0.036, x=0.34),
    rim_style="turbofan", rim_color=(0.80, 0.81, 0.83),
    paint=(0.88, 0.22, 0.05), plate_text="MT 2091",
    interior=dict(
        rhd=True, layout="twin", speedo_max=260, tach_max=9, redline=7200,
        small_gauges=("boost", "temp"), needle=(0.98, 0.36, 0.10),
        seat=(0.07, 0.07, 0.08), seat_insert=(0.14, 0.14, 0.16), seat_pattern="stripes",
        seat_accent=(0.80, 0.28, 0.06), rear_seats=False, wheel_r=0.175, steer_ratio=13.5,
        seat_h=0.19, headroom=0.10,
    ),
)

# ------------------------------------------------------------------ Calvesi Fulmine 16V Evo
# Italian five-door rally hatch: boxy, wide flared arches, quad lamps, roof spoiler.
car(
    id="calvesi_fulmine_evo", make="Calvesi", model="Fulmine 16V Evo", year=1992,
    klass="Rally hatch", drive="4WD",
    notes="2.0 turbo four, permanent four-wheel drive, built to win rallies.",
    length=3.90, width=1.77, height=1.38, wheelbase=2.48, front_overhang=0.72,
    wheel_r=0.30, rim_frac=0.64, tyre_w=(0.205, 0.205), track=(1.50, 1.50),
    flare_f=0.05, flare_r=0.05,
    sill_z=0.27, low_crease_z=0.43, floor_z=0.16,
    nose_tip_w=0.90, nose_round=0.30, tail_tip_w=0.94, tail_round=0.22,
    lip_z=0.20, bumper_mid_z=0.33, bumper_top_z=0.50, chin_back=0.03, nose_setback=0.08,
    hood_front_z=0.68, hood_bulge=0.03,
    tail_lip_z=0.30, tail_mid_z=0.42, tail_btop_z=0.56, tail_setback=0.03, tail_top_z=0.92,
    belt_front=0.69, belt_fw=0.74, belt_cowl=0.84, belt_rw=0.87, belt_tail=0.89,
    cowl_dyf=-0.40, cowl_z=0.88, ws_sweep=0.06,
    header_dyf=-1.18, header_sweep=0.04,
    roof_rear_dyr=-0.30, deck_dyr=-0.56, deck_sweep=0.02, deck_z=0.92,
    roof_hw=(0.58, 0.57), rail_drop=0.055, rear_style="hatch",
    doors=4, door_front_dyf=-0.38, door_rear_dyf=-1.42, rear_door_rear_dyr=0.10,
    bpillar_dyf=-1.45, bpillar_w=0.07, quarter_pillar_dyr=0.06, dlo_rear_dyr=(-0.32, -0.22),
    headlight="twin_round", headlight_box=(0.34, 0.78, 0.55, 0.65),
    indicator="outboard", grille="slats", grille_box=(0.0, 0.26, 0.56, 0.65),
    intake_box=(0.0, 0.56, 0.22, 0.36), foglights=True, hood_vents=True,
    taillight="blocks", taillight_box=(0.44, 0.82, 0.58, 0.78),
    exhaust=dict(n=1, side="right", r=0.045, x=0.42),
    stripes="rally", stripe_color=(0.94, 0.94, 0.92), paint2=(0.06, 0.18, 0.55),
    rim_style="dish", rim_color=(0.92, 0.92, 0.90),
    paint=(0.80, 0.06, 0.06), plate_text="CF 16V 92",
    interior=dict(
        rhd=False, layout="quad", speedo_max=240, tach_max=8, redline=6800,
        small_gauges=("boost", "temp", "oil", "fuel"), needle=(0.98, 0.36, 0.10),
        dial_face=(0.10, 0.10, 0.11),
        seat=(0.08, 0.08, 0.09), seat_insert=(0.42, 0.06, 0.06), seat_pattern="pleats",
        seat_type="bucket", rear_seats=True, wheel_r=0.18, wheel_spokes=3, steer_ratio=13.0,
    ),
)

# ------------------------------------------------------------------ Halden Regent V8
# British grand tourer: long hood, slim lamps, fastback 2+2 with wood and leather.
car(
    id="halden_regent_v8", make="Halden", model="Regent V8", year=1996,
    klass="Grand tourer", drive="FR",
    notes="5.3 V8, rear-wheel drive, hand-trimmed cabin, long-legged and heavy.",
    length=4.76, width=1.86, height=1.30, wheelbase=2.70, front_overhang=0.96,
    wheel_r=0.33, rim_frac=0.66, tyre_w=(0.245, 0.265), track=(1.55, 1.56),
    sill_z=0.25, low_crease_z=0.40, floor_z=0.14,
    nose_tip_w=0.70, nose_round=0.64, nose_round_pow=1.8, tail_tip_w=0.86, tail_round=0.52,
    lip_z=0.18, bumper_mid_z=0.31, bumper_top_z=0.47, chin_back=0.06, nose_setback=0.22,
    hood_front_z=0.62, hood_crown=0.035, hood_bulge=0.02,
    tail_lip_z=0.32, tail_mid_z=0.46, tail_btop_z=0.62, tail_setback=0.06, tail_top_z=0.94,
    belt_front=0.62, belt_fw=0.73, belt_cowl=0.80, belt_rw=0.86, belt_tail=0.88,
    fender_peak_f=0.02, fender_peak_r=0.02,
    cowl_dyf=-0.90, cowl_z=0.88, ws_sweep=0.12,
    header_dyf=-1.74, header_sweep=0.06, roof_peak_dyf=-2.0,
    roof_rear_dyr=0.48, deck_dyr=-0.52, deck_sweep=0.10, deck_z=0.95,
    roof_hw=(0.58, 0.55), rail_drop=0.055, rear_style="fast",
    dlo_rear_dyr=(0.30, 0.52), frame_w=0.016,
    door_front_dyf=-0.56, door_rear_dyf=-1.84,
    headlight="slim", headlight_box=(0.44, 0.82, 0.50, 0.56), headlight_slant=0.04,
    indicator="bumper", grille="mesh", grille_box=(0.0, 0.26, 0.40, 0.52),
    intake_box=(0.0, 0.40, 0.20, 0.30),
    taillight="slim", taillight_box=(0.40, 0.84, 0.74, 0.84),
    exhaust=dict(n=2, side="both", r=0.040, x=0.58),
    rim_style="multispoke", rim_color=(0.84, 0.85, 0.87),
    paint=(0.04, 0.22, 0.24), plate_text="R8 HLD",
    interior=dict(
        rhd=True, layout="quad", speedo_max=280, tach_max=7, redline=6000,
        small_gauges=("oil", "temp", "fuel", "volt"), dial_face=(0.90, 0.87, 0.78),
        dial_mark=(0.08, 0.07, 0.06), needle=(0.10, 0.10, 0.10),
        seat=(0.62, 0.52, 0.36), seat_insert=(0.68, 0.58, 0.42), seat_pattern="pleats",
        seat_type="comfort", wood=(0.30, 0.13, 0.05), wheel_rim=(0.32, 0.15, 0.06),
        wheel_spokes=4, wheel_r=0.19, steer_ratio=16.0, rear_seats=True,
        trim=(0.56, 0.47, 0.33), headliner=(0.66, 0.62, 0.54),
    ),
)

# ------------------------------------------------------------------ Velloro Aurea GTR
# The Aurea built for endurance GT racing: wide body, splitter, big wing, race livery.
car(
    **{k: v for k, v in AUREA.items() if k not in (
        "id", "model", "klass", "notes", "width", "track", "wing", "paint", "plate_text",
        "rim_style", "rim_color", "lip_z", "sill_z", "exhaust", "tyre_w", "interior", "flare_r",
        "headlight", "headlight_box")},
    id="velloro_aurea_gtr", model="Aurea GTR", klass="GT race car",
    notes="Endurance racer: fixed lamps, wide arches, splitter, high wing, race livery.",
    width=2.04, track=(1.66, 1.70), flare_f=0.05, flare_r=0.08, tyre_w=(0.29, 0.34),
    lip_z=0.09, sill_z=0.18, side_skirt=0.04, splitter=0.06,
    headlight="rect", headlight_box=(0.50, 0.80, 0.39, 0.45), headlight_slant=0.0,
    wing=dict(h=0.22, chord=0.32, span=1.80, dyr=-0.56, angle=12, uprights=0.40, endplates=True,
              color="black"),
    exhaust=dict(n=2, side="both", r=0.05, x=0.24),
    mirrors="race", plates=False,
    rim_style="mesh", rim_color=(0.20, 0.20, 0.22),
    paint=(0.96, 0.45, 0.04), paint2=(0.06, 0.06, 0.07), stripes="race",
    stripe_color=(0.08, 0.08, 0.09), race_number=7, sun_strip="VELLORO",
    livery_text="AUREA", plate_text="",
    interior=dict(
        rhd=False, layout="race", speedo_max=360, speedo_step=40, tach_max=10, redline=8400,
        small_gauges=("oil", "temp"), needle=(1.0, 0.88, 0.15), dial_accent=(0.96, 0.45, 0.04),
        dash=(0.07, 0.07, 0.075), dash2=(0.06, 0.06, 0.065), seat=(0.06, 0.06, 0.07),
        seat_insert=(0.09, 0.09, 0.10), seat_pattern="race", seat_accent=(0.96, 0.45, 0.04),
        seat_type="bucket", passenger_seat=False, rear_seats=False, stripped=True, radio=False,
        cage=(0.10, 0.10, 0.11), extinguisher=True, shift_light=True,
        wheel_r=0.16, wheel_rim=(0.19, 0.19, 0.20), wheel_mark=(0.98, 0.85, 0.10), steer_ratio=11.0,
        seat_h=0.16, headroom=0.10,
    ),
)


def by_id(car_id):
    for c in ROSTER:
        if c["id"] == car_id:
            return c
    raise KeyError(car_id)
