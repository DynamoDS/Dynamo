## In Depth
IsNull will return a boolean value based on whether an object is null. In the example below, List.GetItemAtIndex picks items from the list "A".."F" using eight random indices between 0 and 9. Indices beyond the end of the list return null, and passing the results through IsNull returns true for each null item. This list of booleans can then be used with List.FilterByBoolMask to remove the nulls.
___
## Example File

![IsNull](./DSCore.Object.IsNull_img.jpg)

