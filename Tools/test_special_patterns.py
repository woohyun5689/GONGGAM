import unittest
from special_patterns import arrange_special, validate_arrangement


class SpecialArrangementTests(unittest.TestCase):
    def test_traces_reserve_one_hand_and_preserve_side_holds(self):
        notes = [dict(lane=0, time=1.5 + i * .5, chainId=7 if i in (7, 8) else 0) for i in range(61)]
        notes += [dict(lane=2, time=2 + i * 1.5, chainId=0) for i in range(20)]
        notes.sort(key=lambda n: (n['time'], n['lane']))
        arranged, paths = arrange_special(notes, 120, 34)
        self.assertEqual(arrange_special(notes, 120, 34), (arranged, paths))
        self.assertEqual([{k: v for k, v in n.items() if k != 'gesture'} for n in arranged if n.get('chainId') == 7],
                         [n for n in notes if n.get('chainId') == 7])
        self.assertTrue(all(n.get('special') for n in arranged if n['lane'] == 2))
        report = validate_arrangement(arranged, 34)
        self.assertGreater(report['special_path_count'], 3)
        for path in paths:
            during = [n for n in arranged if n['lane'] != 2 and path['start_seconds'] <= n['time'] <= path['end_seconds']]
            self.assertEqual(len(during), len({n['time'] for n in during}))

    def test_validation_rejects_ordinary_centre_taps(self):
        with self.assertRaises(AssertionError):
            validate_arrangement([dict(lane=2, time=2)], 30)


if __name__ == '__main__':
    unittest.main()
