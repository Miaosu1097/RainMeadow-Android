// source: Menu/LobbyCreateMenu.cs
using System;
class Box { public int valueInt; }
static class Mathf { public static int Clamp(int x,int lo,int hi)=>Math.Min(hi,Math.Max(x,lo)); }
class LobbyCreateMenu {
  Box lobbyLimitNumberTextBox=new Box();
  int maxPlayerCount;
// method: ApplyLobbyLimit
  static int Main() {
    var menu=new LobbyCreateMenu();
    int[] typed={0,99,2,32,4}, want={2,32,2,32,4};
    int errors=0;
    for (int i=0;i<typed.Length;i++) {
      menu.lobbyLimitNumberTextBox.valueInt=typed[i];
      menu.ApplyLobbyLimit();
      if(menu.lobbyLimitNumberTextBox.valueInt!=want[i] || menu.maxPlayerCount!=want[i]) {
        Console.WriteLine($"typed {typed[i]}, request {menu.maxPlayerCount}, expected {want[i]}");
        errors++;
      }
    }
    return errors;
  }
}
