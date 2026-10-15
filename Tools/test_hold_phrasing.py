import unittest
import numpy as np
import hold_phrasing as holds


class HoldPhrasingTests(unittest.TestCase):
    def tone(self, envelope):
        time = np.arange(len(envelope)) / holds.RATE
        return envelope * (np.sin(2 * np.pi * 440 * time) + 0.4 * np.sin(2 * np.pi * 880 * time))

    def test_continuous_tonal_sound_supports_a_hold(self):
        audio = self.tone(np.full(holds.RATE * 2, 0.2))
        metrics = holds.sustain_metrics(holds.tonal_evidence(audio), 0.4, 1.4)
        self.assertTrue(holds.supported(metrics), metrics)

    def test_repeated_short_notes_and_silence_do_not_become_holds(self):
        time = np.arange(holds.RATE * 2) / holds.RATE
        for envelope in [np.zeros_like(time), 0.2 * ((time % 0.25) < 0.055)]:
            metrics = holds.sustain_metrics(holds.tonal_evidence(self.tone(envelope)), 0.4, 1.4)
            self.assertFalse(holds.supported(metrics), metrics)

    def test_a_breath_between_notes_breaks_the_sustain(self):
        envelope = np.full(holds.RATE * 2, 0.2)
        envelope[int(0.85 * holds.RATE):int(1.02 * holds.RATE)] = 0
        metrics = holds.sustain_metrics(holds.tonal_evidence(self.tone(envelope)), 0.4, 1.4)
        self.assertFalse(holds.supported(metrics), metrics)

    def fixture(self):
        time = np.arange(0, 12, 0.01)
        energy = np.zeros((len(time), len(holds.PITCHES)))
        for start, end in [(2, 3.12), (5.5, 6.32), (9, 9.6)]:
            energy[(time >= start) & (time < end), np.where(holds.PITCHES == 69)[0][0]] = 1
        evidence = {"times": time, "energy": energy, "edge_energy": energy.copy(),
                    "rms": np.full(len(time), 0.2)}
        events = [{"time": 2 + step * 0.5, "lanes": [step % 5], "beat_position": step + 4,
                   "subdivision": "quarter", "role_hints": ["melodic_attack"],
                   "band_strengths": {"percussive_attack": 0.1}} for step in range(17)]
        notes = [{"lane": event["lanes"][0], "time": event["time"]} for event in events]
        profile = {"bpm": 120, "percussion_intro_beats": 0}
        return notes, events, evidence, profile

    def test_phrase_arrangement_is_deterministic_and_avoids_zigzags(self):
        notes, events, evidence, profile = self.fixture()
        arranged, paths = holds.arrange_holds(notes, events, evidence, profile, 0)
        self.assertTrue(paths)
        self.assertEqual((arranged, paths), holds.arrange_holds(notes, events, evidence, profile, 0))
        self.assertGreater(len(paths), len({path["phrase"] for path in paths}),
                           "Separate sustained notes within four bars must not be discarded by a quota.")
        for path in paths:
            self.assertGreaterEqual(path["duration_seconds"], holds.minimum_hold_seconds(profile["bpm"]))
            self.assertEqual(len(path["points"]), 2)
            self.assertEqual(path["points"][0]["lane"], path["points"][-1]["lane"])
        self.assertAlmostEqual(paths[0]["end"], 3.12, places=5)

    def test_lanes_alone_cannot_create_a_hold_without_audio_evidence(self):
        notes, events, evidence, profile = self.fixture()
        evidence["energy"][:] = 0
        arranged, paths = holds.arrange_holds(notes, events, evidence, profile, 0)
        self.assertEqual(paths, [])
        self.assertEqual(arranged, notes)

    def test_percussion_only_attacks_remain_taps(self):
        notes, events, evidence, profile = self.fixture()
        for event in events:
            event["role_hints"] = ["percussive_attack"]
        _, paths = holds.arrange_holds(notes, events, evidence, profile, 0)
        self.assertEqual(paths, [])

    def test_sustained_background_cannot_start_at_an_unrelated_attack(self):
        notes, events, evidence, profile = self.fixture()
        evidence["energy"][:, np.where(holds.PITCHES == 69)[0][0]] = 1
        evidence["edge_energy"][:] = evidence["energy"]
        _, paths = holds.arrange_holds(notes, events, evidence, profile, 0)
        self.assertEqual(paths, [])

    def test_offbeat_onset_can_start_a_hold(self):
        notes, events, evidence, profile = self.fixture()
        for event in events:
            event["subdivision"] = "eighth"
        _, paths = holds.arrange_holds(notes, events, evidence, profile, 0)
        self.assertTrue(paths)

    def test_short_window_finds_release_without_stretching_to_a_beat(self):
        time = np.arange(holds.RATE * 3) / holds.RATE
        audio = self.tone(0.2 * ((time >= 0.5) & (time < 1.63)))
        evidence = holds.tonal_evidence(audio)
        pitch = int(np.where(holds.PITCHES == 69)[0][0])
        boundary = holds.component_boundary(evidence, 0.5, pitch, 2.5)
        self.assertIsNotNone(boundary)
        self.assertAlmostEqual(boundary[0], 1.63, delta=0.035)

    def test_background_sound_does_not_fill_a_gap_in_the_held_component(self):
        time = np.arange(holds.RATE * 3) / holds.RATE
        envelope = 0.2 * (((time >= 0.5) & (time < 1.25)) | ((time >= 1.34) & (time < 2)))
        audio = self.tone(envelope) + 0.25 * np.sin(2 * np.pi * 293.665 * time)
        evidence = holds.tonal_evidence(audio)
        pitch = int(np.where(holds.PITCHES == 69)[0][0])
        boundary = holds.component_boundary(evidence, 0.5, pitch, 2.5)
        self.assertIsNotNone(boundary)
        self.assertAlmostEqual(boundary[0], 1.25, delta=0.035)

    def test_repeated_short_tones_over_a_pad_stay_taps(self):
        time = np.arange(holds.RATE * 3) / holds.RATE
        audio = self.tone(0.2 * ((time >= 0.5) & ((time - 0.5) % 0.25 < 0.08)))
        audio += 0.25 * np.sin(2 * np.pi * 293.665 * time)
        evidence = holds.tonal_evidence(audio)
        events = [{"time": t, "beat_position": t * 2, "subdivision": "quarter",
                   "role_hints": ["melodic_attack"]} for t in [1.5, 2, 2.5]]
        notes = [{"time": t, "lane": 0} for t in [1.5, 2, 2.5]]
        self.assertEqual(holds.hold_candidates(notes, events, evidence,
                         {"bpm": 120, "percussion_intro_beats": 0}, 0), [])

    def test_analysis_time_limit_does_not_invent_a_release(self):
        time = np.arange(holds.RATE * 3) / holds.RATE
        evidence = holds.tonal_evidence(self.tone(0.2 * (time >= 0.5)))
        pitch = int(np.where(holds.PITCHES == 69)[0][0])
        self.assertIsNone(holds.component_boundary(evidence, 0.5, pitch, 1.8))


if __name__ == "__main__":
    unittest.main()
