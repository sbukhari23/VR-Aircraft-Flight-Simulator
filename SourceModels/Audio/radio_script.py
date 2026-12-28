"""The radio script: every line with its speaker, subtitle, voice and (where the words are said differently) what is spoken.
Writes radio_lines.json for make_radio.ps1 and process_radio.py.

Wording: brevity words after the multi-service brevity code list (BRAA, picture, clean, hostile, fox two/three, pitbull, rifle, splash,
mud, saddled, visual, defending, winchester, joker, bingo). Tower: callsign, wind, runway, clearance, and "check wheels down", which
military towers add. Numbers digit by digit, nine = niner. Voices: T tower, L the pilot, W wingman, C controller, A and B other traffic."""
import json, os
WIND, SW = "wind 340 at 6", "wind three four zero at six"
S = "Kestrel One One"
def rw(t): return t.replace(". {w}", ". W" + WIND[1:]).replace("{w}", WIND), t.replace("{w}", SW)
L = []
def add(id, who, voice, text, spoken=None, click="both"):
    a, b = rw(text); L.append(dict(id=id, speaker=who, text=a, voice=voice, spoken=(rw(spoken)[1] if spoken else b), click=click))
T, P, W, C, R = ("GROUND", "T"), ("KESTREL 1", "L"), ("KESTREL 2", "W"), ("LIGHTHOUSE", "C"), ("RANGE", "C")
TW = ("TOWER", "T")
# --- on the ground
add("tower_start", *T, f"{S}, Ground. Start approved. {{w}}, altimeter 29.92. Call when ready to taxi.", f"{S}, Ground. Start approved. {{w}}, altimeter two niner niner two. Call when ready to taxi.")
add("lead_taxi", *P, f"Ground, {S}, engines running, ready to taxi.")
add("tower_taxi", *T, f"{S}, Ground. Taxi to runway 36, hold short. Contact Tower when ready.", f"{S}, Ground. Taxi to runway three six, hold short. Contact Tower when ready.")
add("lead_ready", *P, f"Tower, {S}, holding short runway 36, ready for departure.", f"Tower, {S}, holding short, runway three six, ready for departure.")
add("tower_takeoff", *TW, f"{S}, Tower. {{w}}, runway 36, cleared for takeoff.", f"{S}, Tower. {{w}}, runway three six, cleared for takeoff.")
add("lead_takeoff", *P, f"Cleared for takeoff, runway 36, {S}.", f"Cleared for takeoff, runway three six, {S}.")
add("tower_departure", *TW, f"{S}, contact Lighthouse. Good flight.")
add("tower_departure_range", *TW, f"{S}, contact Range Control. Good flight.")
# --- coming home
add("lead_inbound", *P, f"Tower, {S}, inbound for landing, full stop.")
add("tower_inbound", *TW, f"{S}, Tower. Runway 36 in use, {{w}}. Report final.", f"{S}, Tower. Runway three six in use, {{w}}. Report final.")
add("tower_land", *TW, f"{S}, check wheels down. {{w}}, runway 36, cleared to land.", f"{S}, check wheels down. {{w}}, runway three six, cleared to land.")
add("tower_land_18", *TW, f"{S}, check wheels down. {{w}}, runway 18, cleared to land.", f"{S}, check wheels down. {{w}}, runway one eight, cleared to land.")
add("lead_land", *P, f"Gear down and locked, cleared to land, {S}.")
add("lead_land_nogear", *P, f"Cleared to land, {S}.")
add("tower_gear", *TW, f"{S}, go around! Go around! Your gear is up!")
add("tower_landed", *TW, f"{S}, exit when able, contact Ground. Welcome back.")
# --- emergencies
add("lead_engine", *P, f"Mayday, mayday, mayday. {S}, engine failure, returning to base.")
add("lead_fire", *P, f"Mayday, mayday, mayday. {S}, engine fire, returning to base.")
add("lead_hyd", *P, f"{S}, declaring an emergency. Hydraulic failure, returning to base.")
add("lead_elec", *P, f"{S}, declaring an emergency. Electrical failure, returning to base.")
add("lead_jam", *P, f"{S}, declaring an emergency. Flight control failure, returning to base.")
add("tower_emergency", *TW, f"{S}, Tower. Roger your emergency. {{w}}, any runway is yours. Crash crew is standing by.")
# --- the pilot in a fight
for i, w in enumerate("one two".split() + ["three", "four", "five", "six"], 1): add(f"lead_splash{i}", *P, f"Splash {w}!")
add("lead_fox2", *P, "Fox two!"); add("lead_fox3", *P, "Fox three!"); add("lead_pitbull", *P, "Pitbull!"); add("lead_rifle", *P, "Rifle!"); add("lead_away", *P, "One away.")
add("lead_guns", *P, "Guns, guns, guns!"); add("lead_hit", *P, "Good hit, target destroyed."); add("lead_defending", *P, f"{S}, defending!"); add("lead_winchester", *P, f"{S}, winchester.")
add("lead_joker", *P, f"{S}, joker."); add("lead_bingo", *P, f"{S}, bingo fuel, returning to base."); add("lead_commit", *P, f"{S}, commit.")
add("lead_checkin", *P, f"Lighthouse, {S}, checking in, two ships, request picture."); add("lead_range", *P, f"Range Control, {S}, checking in, single ship, request range status.")
# --- wingman
add("wing_airborne", *W, "Two's airborne, visual, joining."); add("wing_inposition", *W, "Two's saddled."); add("wing_engage", *W, "Two's engaged!"); add("wing_splash", *W, "Two, splash one!"); add("wing_hit_target", *W, "Two, good hit, target destroyed.")
add("wing_rifle", *W, "Two, rifle!"); add("wing_fox2", *W, "Two, fox two!"); add("wing_fox3", *W, "Two, fox three!"); add("wing_mud", *W, "Two, mud! They have us on radar. Get low!"); add("wing_player_hit", *W, "One, you're hit! Check your jet!")
for side, h in (("left", "l"), ("right", "r")):
    add("wing_sam_" + h, *W, f"SAM launch, {side} side! Break {side}! Chaff!", f"Sam launch, {side} side! Break {side}! Chaff, chaff!")
    add("wing_heat_" + h, *W, f"One, break {side}! Flares, flares!")
    add("wing_radar_" + h, *W, f"Missile, {side} side! Notch {side}! Chaff!", f"Missile, {side} side! Notch {side}! Chaff, chaff!")
# --- controller
add("lh_canyon", *C, "Kestrel, Lighthouse. Hostile radar covers the mountains. Stay in the canyon, below the ridges.")
add("lh_canyon_in", *C, "Kestrel, follow the river north to the lake.")
add("lh_detected", *C, "Kestrel, hostile radar has you. Descend, descend.")
add("lh_target", *C, "Kestrel, Lighthouse. Target area on the nose, four miles. Radar and launchers are hostile. Weapons free.")
add("lh_targets_done", *C, "Kestrel, Lighthouse. All targets destroyed. Good work.")
add("lh_cap", *C, "Kestrel, Lighthouse, picture clean. Hold over the island. Expect hostile fighters from the north.")
add("lh_clean", *C, "Kestrel, Lighthouse, picture clean. Airspace is yours.")
add("lh_clear", *C, "Kestrel, Lighthouse. Hostile group vanished, picture clean. Return to base.")
add("lh_vanished", *C, "Kestrel, Lighthouse. Hostile group vanished. Stand by for picture.")
add("lh_storm", *C, "Kestrel, weather advisory. Thunderstorms over the mountains. Expect severe turbulence.")
add("range_hot", *R, f"{S}, Range Control. Range is hot. Ground targets and three airborne targets, north of the field. Cleared to engage.")
# a BRAA call is put together from pieces: bearing, range, altitude, aspect
add("lh_group", *C, "Kestrel, Lighthouse, group BRAA", "Kestrel, Lighthouse, group, brah", "start")
add("lh_new", *C, "Kestrel, Lighthouse, pop-up group BRAA", "Kestrel, Lighthouse, pop up group, brah", "start")
D = "zero one two three four five six seven eight niner".split()
for b in range(10, 361, 10): add(f"b{b:03}", *C, f"{b:03}", " ".join(D[int(c)] for c in f"{b:03}") + ",", "none")
N = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty".split()
def num(n): return N[n] if n <= 20 else {2: "twenty", 3: "thirty", 4: "forty"}[n // 10] + ("" if n % 10 == 0 else " " + N[n % 10])
for n in list(range(1, 21)) + [25, 30, 35, 40]: add(f"r{n:02}", *C, f"{n} miles", num(n) + ",", "none")
for n in range(1, 31): add(f"a{n:02}", *C, f"{n},000", num(n) + " thousand,", "none")
for k in ("hot", "flanking", "beaming", "cold"): add("s_" + k, *C, k + ", hostile.", None, "end")
# --- other traffic at the airfield, heard now and then
F, G = "Falcon Two One", "Cargo Four Seven"
add("amb_1", "TOWER", "T", f"{G}, Tower. Continue approach, traffic is a fighter in the pattern.")
add("amb_2", "FALCON 21", "A", f"Ground, {F}, request taxi to the hangar.")
add("amb_3", "GROUND", "T", f"{F}, Ground. Taxi to parking, give way to the fuel truck.")
add("amb_4", "CARGO 47", "B", f"Tower, {G}, one five miles south, inbound.")
add("amb_5", "GROUND", "T", "All stations, Ground. Altimeter two niner niner two.")
add("amb_6", "FALCON 21", "A", f"Ground, {F}, parked, shutting down. Good day.")
add("amb_7", "TOWER", "T", f"{G}, Tower. Hold south of the field at three thousand.")
add("amb_8", "CARGO 47", "B", f"{G}, holding south, three thousand.")
json.dump(dict(lines=L), open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "radio_lines.json"), "w"), indent=1)
print(len(L), "lines"); assert len({l["id"] for l in L}) == len(L)
