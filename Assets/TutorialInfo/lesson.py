stones = "aAAbbbba"  
jewels = "aA"
x = 0
for i in stones:
    if i in jewels:
         x+=1
print(x)