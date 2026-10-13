"""Behavioral checks for the offline audio-to-chart pipeline; python -B -m unittest discover -s Tools."""
import unittest
from unittest.mock import patch

import numpy as np

import generate_charts as charts


class InstrumentCueTests(unittest.TestCase):
    def test_hold_phrases_preserve_attacks_and_avoid_chords_and_jumps(self):
        notes = [{"lane": lane, "time": 3 + index * 0.25} for index, lane in enumerate([0, 1, 2, 1, 4, 0])]
        original = [(note["lane"], note["time"]) for note in notes]
        paths = charts.add_hold_paths(notes)
        self.assertEqual(len(paths), 1)
        self.assertEqual(len(paths[0]["points"]), 4)
        self.assertEqual([(note["lane"], note["time"]) for note in notes], original)
        self.assertEqual(charts.add_hold_paths(notes), paths, "Regeneration must be deterministic.")
        chord = [{"lane": 0, "time": 3.0}, {"lane": 1, "time": 3.5},
                 {"lane": 3, "time": 3.5}, {"lane": 2, "time": 4.0}]
        self.assertEqual(charts.add_hold_paths(chord), [])

    def test_silence_never_becomes_an_attack(self):
        self.assertEqual(len(charts.detect_attacks(np.zeros(200), np.zeros((200, 3)), np.zeros(200))), 0)

    def test_quiet_accompaniment_can_be_found_under_a_flat_mixed_envelope(self):
        bands = np.zeros((200, 3))
        bands[100, 0] = 1.5
        attacks = charts.detect_attacks(np.full(200, 0.2), bands, np.full(200, 0.1))
        self.assertIn(100, attacks)

    def test_single_band_hits_do_not_create_chords(self):
        times = np.arange(0, 24, 0.25)
        bands = np.zeros((len(times), 3))
        bands[:, 0] = 1.5
        with patch.object(charts, "fit_grid", return_value=0.0):
            notes, events, _ = charts.create_notes(24, times, np.ones(len(times)), bands,
                                                  charts.PROFILES["MarinoImSorryMom"])
        self.assertTrue(notes)
        self.assertTrue(all(len(event["lanes"]) == 1 for event in events))

    def test_drum_intro_rest_and_fine_note_budget_preserve_playability(self):
        profile = charts.PROFILES["TakPppp"]
        beat = 60 / profile["bpm"]
        times = np.arange(0, 48, beat / 4)
        bands = np.tile([1.2, 1.3, 2.0], (len(times), 1))
        with patch.object(charts, "fit_grid", return_value=0.0):
            notes, events, _ = charts.create_notes(48, times, np.ones(len(times)), bands, profile)
        intro = [event for event in events if event["time"] < 16 * beat - 0.00001]
        self.assertTrue(intro)
        self.assertTrue(all("percussive_attack" not in event["role_hints"] for event in intro))
        self.assertTrue(any("percussive_attack" in event["role_hints"] for event in events))
        fine = [event for event in events if event["subdivision"] == "sixteenth"]
        self.assertTrue(fine)
        counts = charts.Counter(int(event["beat_position"] // 16) for event in fine)
        self.assertLessEqual(max(counts.values()), profile["sixteenths_per_four_bars"])
        charts.validate_notes(notes, 48)


if __name__ == "__main__":
    unittest.main()
