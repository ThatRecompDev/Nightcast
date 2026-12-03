// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using Phantom.Relay.App.Setup;

namespace Phantom.Relay.App.Tests.Setup;

/// <summary>
/// The QR code checked against a reference: Python's qrcode 8 made <see cref="Reference"/> from the same link at
/// version 4, level M, mask 2, in byte mode; every version 1 to 10 also decoded with zxing-cpp when written (2026-12-03).
/// </summary>
public sealed class QrCodeTests
{
    private const string Link = "https://gateway.example/#pair=AbCdEfGhIjKlMnOpQrStUv";

    private const string Reference =
        "#######....####..####..#..#######\n" +
        "#.....#..###.###.#....#...#.....#\n" +
        "#.###.#.#.##.#...##..###..#.###.#\n" +
        "#.###.#.#..#..###.....#.#.#.###.#\n" +
        "#.###.#.#.#..#.#.##..##...#.###.#\n" +
        "#.....#.##....###....#..#.#.....#\n" +
        "#######.#.#.#.#.#.#.#.#.#.#######\n" +
        "........#...#.##..######.........\n" +
        "#.#####..##...####..#.##..#####..\n" +
        "###..#.#.#..#...#.######..##.##.#\n" +
        "..##.###.##.#..##.#.##....#.#.##.\n" +
        "####.......##.##....##...#..#####\n" +
        ".#..#.#..#.#......#####.##.#.#...\n" +
        "##..##.#...#..###..##.##..#..####\n" +
        "##..#.#..##...#.....##...###..##.\n" +
        "#.#.#....#.####.#...###..######..\n" +
        ".#...##.##...#...##....###.##.#.#\n" +
        ".#####.....####.######.#..##.##..\n" +
        "#.....##...#..####..##..#.###.##.\n" +
        "##.#...###.#.###.##..##...#####.#\n" +
        "#...#.###..#..###...#.#.##.###...\n" +
        "#.#......###...#.##.#.#......##.#\n" +
        "#.#.##########.###....#.##..####.\n" +
        "#.#..#....##.#.#....##...##..##..\n" +
        "#.##..##...#..##.##...#######..#.\n" +
        "........#..#.#..#.####.##...#.#.#\n" +
        "#######....#.###..#....##.#.#.##.\n" +
        "#.....#.####..##.....#.##...####.\n" +
        "#.###.#.#..#..##..#####.######...\n" +
        "#.###.#.##.##.###..#######..#####\n" +
        "#.###.#.#..#.....##.###.#.##.....\n" +
        "#.....#...#.#...#..#.##...#.###..\n" +
        "#######.##.##...##..#.######..##.\n";

    [Fact]
    public void A_pairing_link_is_module_for_module_the_reference_code()
    {
        var code = QrCode.Encode(Link, 2);

        Assert.Equal(4, code.Version);
        Assert.Equal(33, code.Size);
        Assert.Equal(Reference, code.ToString());
    }

    [Fact]
    public void The_smallest_version_that_holds_the_text_is_chosen()
    {
        Assert.Equal(1, QrCode.Encode("a").Version);
        Assert.Equal(1, QrCode.Encode(new string('x', 14)).Version);
        Assert.Equal(2, QrCode.Encode(new string('x', 15)).Version);
        Assert.Equal(10, QrCode.Encode(new string('x', 213)).Version);
        Assert.Throws<ArgumentException>(() => QrCode.Encode(new string('x', 214)));
    }

    [Fact]
    public void The_finders_sit_in_three_corners_with_the_dark_module()
    {
        var code = QrCode.Encode(Link);
        int last = code.Size - 1;

        foreach (var (x, y) in new[] { (0, 0), (last - 6, 0), (0, last - 6) })
        {
            Assert.True(code.IsDark(x, y) && code.IsDark(x + 6, y + 6) && code.IsDark(x + 3, y + 3));
            Assert.False(code.IsDark(x + 1, y + 1));
        }

        Assert.True(code.IsDark(8, code.Size - 8));
    }

    [Fact]
    public void The_best_mask_is_chosen_and_the_same_every_time()
    {
        var first = QrCode.Encode(Link);

        Assert.InRange(first.Mask, 0, 7);
        Assert.Equal(first.ToString(), QrCode.Encode(Link).ToString());
        Assert.Equal(QrCode.Encode(Link, first.Mask).ToString(), first.ToString());
    }
}
